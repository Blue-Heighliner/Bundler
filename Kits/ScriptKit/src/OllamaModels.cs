namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Puts a model that a bundle carries in Ollama's own folder layout into the models folder of the Ollama service, and takes it out again.
/// </summary>
public interface IOllamaModels
{
    /// <summary>
    /// Installs the model of a bundle: checks that the running Ollama is new enough, moves the model files in (renaming them when they are on
    /// one disk) and notes in the records what it put there.
    /// </summary>
    /// <param name="payload">The payload folder, with <c>model.info</c> and <c>ollama-models</c>.</param>
    /// <param name="records">The records of the install.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The name of the model, such as <c>gemma4:26b</c>.</returns>
    /// <exception cref="InvalidOperationException">Ollama is missing or too old, or there is not enough free space.</exception>
    Task<string> Install(string payload, IScriptRecords records, CancellationToken cancellation = default);

    /// <summary>Removes the model that the install put there, and the files no other model uses.</summary>
    /// <param name="records">The records of the install.</param>
    /// <param name="fallbackName">The name to report when the records have none.</param>
    /// <returns>The name of the model.</returns>
    string Uninstall(IScriptRecords records, string fallbackName);

    /// <summary>Checks that Ollama lists a model, waiting for the service to answer.</summary>
    /// <param name="name">The model.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when the model is listed.</returns>
    /// <exception cref="InvalidOperationException">Ollama does not list the model.</exception>
    Task Verify(string name, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class OllamaModels(ICommandRunner runner, IToolVersions versions, ISystemd systemd, IScriptOutput output, string models = "/usr/share/ollama/.ollama/models") : IOllamaModels
{
    /// <inheritdoc />
    public async Task<string> Install(string payload, IScriptRecords records, CancellationToken cancellation = default)
    {
        Dictionary<string, string> info = File.ReadAllLines(Path.Combine(payload, "model.info")).Select(line => line.Split('=', 2)).ToDictionary(parts => parts[0], parts => parts[1]);
        string name = info["model"];
        await CheckOllama(name, info["requires_ollama"], cancellation);

        string source = Directory.EnumerateFiles(Path.Combine(payload, "ollama-models", "manifests"), "*", SearchOption.AllDirectories).First();
        string relative = Path.GetRelativePath(Path.Combine(payload, "ollama-models"), source);
        string manifest = Path.Combine(models, relative);
        Directory.CreateDirectory(Path.Combine(models, "blobs"));
        Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);
        string[] blobs = [.. Digests(File.ReadAllText(source))];
        string? oldManifest = null;
        bool installed = false;
        if (File.Exists(manifest))
        {
            installed = File.ReadAllBytes(manifest).AsSpan().SequenceEqual(File.ReadAllBytes(source))
                && blobs.All(hex => File.Exists(BlobPath(hex)) && new FileInfo(BlobPath(hex)).Length == new FileInfo(PayloadBlob(payload, hex)).Length);
            if (installed)
            {
                output.Info($"{name}: already installed, skipped");
            }
            else
            {
                output.Info($"{name}: replacing the installed version with the one in the bundle");
                oldManifest = File.ReadAllText(manifest);
            }
        }
        else
        {
            output.Info($"{name}: not on this computer, installing");
        }

        if (!installed)
        {
            await Copy(payload, source, manifest, blobs, long.Parse(info["bytes"]), oldManifest, records, cancellation);
        }

        records.Write("model", name);
        records.Write("manifest", manifest);
        return name;
    }

    /// <inheritdoc />
    public string Uninstall(IScriptRecords records, string fallbackName)
    {
        string name = records.Read("model")?.Trim() ?? fallbackName;
        string? manifest = records.Read("manifest")?.Trim();
        if (string.IsNullOrEmpty(manifest))
        {
            return name;
        }

        if (!records.IsOwned("model"))
        {
            output.Info($"{name} was already on this computer and was not installed by this bundle, so it is left in place");
        }
        else if (File.Exists(manifest))
        {
            string[] digests = [.. Digests(File.ReadAllText(manifest))];
            string relative = Path.GetRelativePath(Path.Combine(models, "manifests"), manifest);
            Delete(manifest);
            Delete(Path.Combine(models, "manifests-v2", relative));
            RemoveUnused(digests);
        }

        return name;
    }

    /// <inheritdoc />
    public async Task Verify(string name, CancellationToken cancellation = default)
    {
        if (!systemd.IsRunning)
        {
            output.Info("systemd is not running here, Ollama lists the model at the next boot");
            return;
        }

        string listed = string.Empty;
        for (int attempt = 0; attempt < 30; attempt++)
        {
            ScriptCommandResult result = await runner.Run(new() { FileName = "ollama", Arguments = ["list"], Check = false }, cancellation);
            if (result.Success)
            {
                listed = result.Output;
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellation);
        }

        if (!listed.Contains(name, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Ollama does not list {name} after the install");
        }

        output.Info(listed.Trim());
    }

    private string BlobPath(string hex)
        => Path.Combine(models, "blobs", "sha256-" + hex);

    private string PayloadBlob(string payload, string hex)
        => Path.Combine(payload, "ollama-models", "blobs", "sha256-" + hex);

    private IEnumerable<string> Digests(string manifest)
        => Regex.Matches(manifest, "sha256:([0-9a-f]{64})").Select(match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal);

    private async Task<string> Sha256(string path, CancellationToken cancellation)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
    }

    private async Task CheckOllama(string name, string needed, CancellationToken cancellation)
    {
        ScriptCommandResult version = await runner.Run(new() { FileName = "ollama", Arguments = ["--version"], Check = false }, cancellation);
        if (!version.Success && version.ExitCode == 127)
        {
            throw new InvalidOperationException("Ollama is not installed (install the ollama bundle first)");
        }

        string have = versions.Find(version.Output + version.Error);
        if (needed.Length > 0 && versions.Compare(have, needed) < 0)
        {
            throw new InvalidOperationException($"Ollama {have} is older than {needed}, which {name} needs");
        }
    }

    private async Task Copy(string payload, string source, string manifest, string[] blobs, long bytes, string? oldManifest, IScriptRecords records, CancellationToken cancellation)
    {
        bool sameDisk = await Device(payload, cancellation) == await Device(models, cancellation);
        long needed = sameDisk ? 2_000_000_000 : bytes + 2_000_000_000;
        long free = new DriveInfo(models).AvailableFreeSpace;
        if (free < needed)
        {
            throw new InvalidOperationException($"not enough free space for the model: {free / 1_000_000_000} GB free, {needed / 1_000_000_000} GB needed");
        }

        output.Step($"Copying {blobs.Length} model files ({bytes} bytes)");
        for (int index = 0; index < blobs.Length; index++)
        {
            string hex = blobs[index];
            string from = PayloadBlob(payload, hex);
            if (File.Exists(BlobPath(hex)) && new FileInfo(BlobPath(hex)).Length == new FileInfo(from).Length && await Sha256(BlobPath(hex), cancellation) == hex)
            {
                output.Info($"file {index + 1} of {blobs.Length} is already in place");
                continue;
            }

            output.Info($"file {index + 1} of {blobs.Length} ({new FileInfo(from).Length / 1_000_000} MB)");
            File.Move(from, BlobPath(hex) + ".partial", overwrite: true);
            if (!sameDisk && await Sha256(BlobPath(hex) + ".partial", cancellation) != hex)
            {
                throw new InvalidDataException($"the copy of model file {hex} is damaged, run the install again");
            }

            File.Move(BlobPath(hex) + ".partial", BlobPath(hex), overwrite: true);
        }

        File.Copy(source, manifest, overwrite: true);
        await runner.Run(new() { FileName = "chown", Arguments = ["-R", "ollama:ollama", Path.GetDirectoryName(models)!] }, cancellation);
        if (oldManifest is not null)
        {
            RemoveUnused([.. Digests(oldManifest)]);
        }

        records.MarkOwned("model");
    }

    private void RemoveUnused(string[] digests)
    {
        foreach (string hex in digests)
        {
            bool used = new[] { "manifests", "manifests-v2" }.Select(folder => Path.Combine(models, folder)).Where(Directory.Exists)
                .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)).Any(file => File.ReadAllText(file).Contains("sha256:" + hex, StringComparison.Ordinal));
            if (!used)
            {
                Delete(BlobPath(hex));
                Delete(Path.Combine(models, "metadata", $"sha256-{hex}.json"));
            }
        }
    }

    private void Delete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private async Task<string> Device(string path, CancellationToken cancellation)
        => (await runner.Run(new() { FileName = "stat", Arguments = ["-c", "%d", path] }, cancellation)).Output.Trim();
}
