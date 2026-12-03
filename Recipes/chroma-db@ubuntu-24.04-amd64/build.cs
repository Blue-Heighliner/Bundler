return await RecipeHost.Run(args, async (build, cancellation) =>
{
    IReadOnlyList<RecipeWheel> wheels = await build.Python.Download(Path.Combine(build.Payload, "wheels"), ["chromadb", "ollama"], "3.12", cancellation: cancellation);
    RecipeWheel chroma = wheels.First(wheel => wheel.Name.Equals("chromadb", StringComparison.OrdinalIgnoreCase));
    await File.WriteAllTextAsync(Path.Combine(build.Payload, "python-licenses.tsv"), build.Python.Format(wheels), cancellation);
    foreach (RecipeWheel wheel in wheels.Where(wheel => wheel.NeedsReview))
    {
        build.Output.Warn($"{wheel.Name} {wheel.Version} has a license that is not on the permissive list: {wheel.License}");
    }

    string model = "nomic-embed-text:latest";
    RecipeModel downloaded = await build.Ollama.Fetch("nomic-embed-text", "latest", Path.Combine(build.Payload, "ollama-models"), cancellation);
    await File.WriteAllTextAsync(Path.Combine(build.Payload, "model.info"), $"model={model}\nrequires_ollama={downloaded.Requires}\nbytes={downloaded.Bytes}\n", cancellation);

    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), [], ["python3-venv"], cancellation);
    build.Component("chroma-db", chroma.Version);
    build.Component("python-packages", $"{wheels.Count} wheels");
    build.Component("nomic-embed-text", $"{downloaded.Parameters} {downloaded.Quantization}");
    build.Component("python-venv", packages.FirstOrDefault(package => package.Name == "python3-venv")?.Version ?? "installed");
});
