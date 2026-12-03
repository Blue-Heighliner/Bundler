return await ScriptHost.Run(args, new ChromaScript());

/// <summary>Installs ChromaDB into a virtual environment as a service, with the Nomic embedding model for Ollama.</summary>
internal sealed class ChromaScript : IInstallScript
{
    private static readonly string root = "/opt/chroma-db";

    private static readonly string data = "/var/lib/chroma-db";

    private static readonly string link = "/usr/local/bin/chroma";

    private static readonly string unit = "/etc/systemd/system/chroma-db.service";

    private static readonly string model = "nomic-embed-text:latest";

    private static readonly string service = """
[Unit]
Description=ChromaDB vector database
After=network.target

[Service]
ExecStart=/opt/chroma-db/venv/bin/chroma run --path /var/lib/chroma-db --host 127.0.0.1 --port 8000
User=chroma
Group=chroma
WorkingDirectory=/var/lib/chroma-db
Environment=HOME=/var/lib/chroma-db
Environment=ANONYMIZED_TELEMETRY=False
Environment=HF_HUB_OFFLINE=1
Restart=on-failure
RestartSec=3

[Install]
WantedBy=multi-user.target
""" + "\n";

    private static string Python => Path.Combine(root, "venv", "bin", "python");

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);

        context.Output.Step("ChromaDB");
        string bundled = Directory.EnumerateFiles(Path.Combine(payload, "wheels"), "chromadb-*.whl").Select(file => context.Decisions.VersionIn(Path.GetFileName(file))).First() ?? throw new InvalidOperationException("the bundle has no chromadb wheel");
        string? have = await InstalledVersion(context, cancellation);
        bool changed = false;
        if (context.Decisions.Install("ChromaDB", have, bundled))
        {
            Directory.CreateDirectory(root);
            await context.Commands.Run(new() { FileName = "python3", Arguments = ["-m", "venv", "--clear", Path.Combine(root, "venv")] }, cancellation);
            await context.Commands.Run(
                new() { FileName = Python, Arguments = ["-m", "pip", "install", "--no-index", "--find-links", Path.Combine(payload, "wheels"), "--disable-pip-version-check", "--no-warn-script-location", $"chromadb=={bundled}", "ollama"], Stream = true },
                cancellation);
            context.Records.MarkOwned("chroma");
            changed = true;
        }

        if (!File.Exists(link) && new FileInfo(link).LinkTarget is null)
        {
            File.CreateSymbolicLink(link, Path.Combine(root, "venv", "bin", "chroma"));
            context.Records.MarkOwned("link");
        }

        context.Output.Step("Service account and data folder");
        if (await context.Accounts.EnsureUser("chroma", data, createHome: false, cancellation: cancellation))
        {
            context.Records.MarkOwned("user");
        }

        Directory.CreateDirectory(data);
        await context.Commands.Run(new() { FileName = "chown", Arguments = ["chroma:chroma", data] }, cancellation);
        changed |= context.Files.WriteIfChanged(unit, service);
        if (context.Systemd.IsRunning)
        {
            await context.Systemd.Reload(cancellation);
            await context.Systemd.Control("enable", "chroma-db", cancellation);
            await context.Systemd.Control(changed ? "restart" : "start", "chroma-db", cancellation);
            await WaitForServer(context, cancellation);
        }
        else
        {
            context.Output.Info("systemd is not running here, the ChromaDB service starts at the next boot");
        }

        context.Output.Step("Nomic embedding model");
        string name = await context.Models.Install(payload, context.Records, cancellation);
        await context.Models.Verify(name, cancellation);
        context.Output.Info($"ChromaDB listens on 127.0.0.1:8000. Its default embedding model needs the internet, so create collections with the Ollama embedding function and {name}: chromadb.utils.embedding_functions.OllamaEmbeddingFunction(url=\"http://localhost:11434\", model_name=\"{name}\")");
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        await context.Systemd.Control("disable --now", "chroma-db", cancellation);
        context.Files.Remove(unit);
        await context.Systemd.Reload(cancellation);
        if (context.Records.IsOwned("link"))
        {
            context.Files.Remove(link);
        }

        if (context.Records.IsOwned("chroma"))
        {
            context.Files.RemoveTree(root);
        }
        else
        {
            context.Output.Info("ChromaDB was already on this computer and was not installed by this bundle, so it is left in place");
        }

        if (context.Files.HasFiles(data))
        {
            context.Output.Warn($"the ChromaDB data is still in {data} (the chroma user is kept). Delete that folder by hand if you do not need it.");
        }
        else if (context.Records.IsOwned("user"))
        {
            await context.Accounts.Remove("chroma", cancellation);
            context.Files.RemoveTree(data);
        }

        context.Models.Uninstall(context.Records, model);
        await context.Apt.RemoveAdded(context.Records, cancellation);
    }

    private async Task<string?> InstalledVersion(ScriptContext context, CancellationToken cancellation)
    {
        if (!File.Exists(Python))
        {
            return null;
        }

        ScriptCommandResult result = await context.Commands.Run(new() { FileName = Python, Arguments = ["-c", "import importlib.metadata as m;print(m.version('chromadb'))"], Check = false }, cancellation);
        return result.Success ? result.Output.Trim() : null;
    }

    private async Task WaitForServer(ScriptContext context, CancellationToken cancellation)
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            ScriptCommandResult result = await context.Commands.Run(new() { FileName = Python, Arguments = ["-c", "import urllib.request;urllib.request.urlopen('http://127.0.0.1:8000/api/v2/heartbeat',timeout=2)"], Check = false }, cancellation);
            if (result.Success)
            {
                context.Output.Info("the ChromaDB service answers");
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellation);
        }

        context.Output.Warn("the ChromaDB service did not answer within 30 seconds (see journalctl -u chroma-db)");
    }
}
