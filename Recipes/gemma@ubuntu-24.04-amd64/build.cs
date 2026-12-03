return await RecipeHost.Run(args, async (build, cancellation) =>
{
    string model = "gemma4:26b";
    RecipeModel downloaded = await build.Ollama.Fetch("gemma4", "26b", Path.Combine(build.Payload, "ollama-models"), cancellation);
    if (downloaded.Parameters != "25.2B" || downloaded.Quantization != "Q4_K_M")
    {
        throw new InvalidOperationException($"gemma4:26b is now {downloaded.Parameters} {downloaded.Quantization}, not 25.2B Q4_K_M. Check what the registry changed before using this bundle.");
    }

    await File.WriteAllTextAsync(Path.Combine(build.Payload, "model.info"), $"model={model}\nrequires_ollama={downloaded.Requires}\nbytes={downloaded.Bytes}\n", cancellation);
    build.Component("gemma", $"{downloaded.Parameters} {downloaded.Quantization}");
});
