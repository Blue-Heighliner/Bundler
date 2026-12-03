return await ScriptHost.Run(args, new GemmaScript());

/// <summary>Installs the Gemma model into Ollama and makes it the model of Cline.</summary>
internal sealed class GemmaScript : IInstallScript
{
    private static readonly int contextLength = 32768;

    private static readonly string dropIn = "/etc/systemd/system/ollama.service.d/zz-bundler-gemma.conf";

    private static readonly string model = "gemma4:26b";

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        long memory = File.ReadLines("/proc/meminfo").Where(line => line.StartsWith("MemTotal:", StringComparison.Ordinal)).Select(line => long.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1])).FirstOrDefault();
        if (memory / 1048576 < 28)
        {
            context.Output.Warn($"this computer has about {memory / 1048576} GB of RAM; Gemma 4 26B needs roughly 24 GB or more and will be very slow or fail to load");
        }

        string name = await context.Models.Install(payload, context.Records, cancellation);

        context.Output.Step("Ollama settings");
        context.Files.WriteIfChanged(dropIn, $"# Written by the gemma bundle of Bundler.\n[Service]\nEnvironment=\"OLLAMA_CONTEXT_LENGTH={contextLength}\"\n");
        if (context.Systemd.IsRunning)
        {
            await context.Systemd.Reload(cancellation);
            await context.Systemd.Control("restart", "ollama", cancellation);
            await context.Models.Verify(name, cancellation);
        }
        else
        {
            context.Output.Info("systemd is not running here, Ollama picks up the settings at the next boot");
        }

        context.Output.Step("Cline model for each user");
        foreach (string user in context.Users)
        {
            context.Output.Info($"user {user}");
            await context.Home.SetJson(user, ClinePath(context, user), ClineSettings(name), cancellation: cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        string name = context.Models.Uninstall(context.Records, model);
        foreach (string user in context.Users)
        {
            if (Directory.Exists(context.Home.Home(user)))
            {
                await context.Home.UnsetJson(user, ClinePath(context, user), ClineSettings(name), cancellation);
            }
        }

        context.Files.Remove(dropIn);
        await context.Systemd.Reload(cancellation);
        await context.Systemd.Control("restart", "ollama", cancellation);
    }

    private string ClinePath(ScriptContext context, string user)
        => Path.Combine(context.Home.Home(user), ".cline", "data", "globalState.json");

    private JsonObject ClineSettings(string name)
        => new() { ["actModeOllamaModelId"] = name, ["planModeOllamaModelId"] = name, ["ollamaApiOptionsCtxNum"] = contextLength.ToString() };
}
