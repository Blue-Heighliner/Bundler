return await RecipeHost.Run(args, async (build, cancellation) =>
{
    RecipeRelease release = await build.GitHub.Newest("godotengine/godot", @"^(\d+\.\d+(?:\.\d+)?)-stable$", [@"^Godot_v.*_mono_linux_x86_64\.zip$", @"_mono_export_templates\.tpz$"], cancellation);
    foreach (RecipeAsset asset in release.Assets)
    {
        await build.Web.Download(asset.Url, Path.Combine(build.Payload, "godot", asset.FileName), asset.Hash, cancellation);
    }

    build.Output.Step("Godot's NuGet packages (Godot.NET.Sdk, GodotSharp) for the offline feed");
    string temporary = Path.Combine(build.Payload, "nupkgs.tmp");
    using (ZipArchive editor = ZipFile.OpenRead(Path.Combine(build.Payload, "godot", release.Assets[0].FileName)))
    {
        foreach (ZipArchiveEntry entry in editor.Entries.Where(entry => entry.FullName.Contains("/GodotSharp/Tools/nupkgs/", StringComparison.Ordinal) && entry.FullName.EndsWith(".nupkg", StringComparison.Ordinal) && !entry.FullName.EndsWith(".snupkg", StringComparison.Ordinal)))
        {
            Directory.CreateDirectory(temporary);
            entry.ExtractToFile(Path.Combine(temporary, entry.Name), overwrite: true);
        }
    }

    build.NuGet.Place(Path.Combine(build.Payload, "nuget"), Directory.EnumerateFiles(temporary));
    Directory.Delete(temporary, recursive: true);
    await build.NuGet.WriteLicenses(Path.Combine(build.Payload, "nuget"), string.Empty, Path.Combine(build.Payload, "nuget-licenses.tsv"), cancellation);

    await build.Apt.Download(Path.Combine(build.Payload, "debs"), [], ["unzip", "libx11-6", "libxcursor1", "libxinerama1", "libxrandr2", "libxi6", "libxext6", "libxrender1", "libxkbcommon0", "libgl1", "libegl1", "libasound2t64", "libpulse0", "libudev1", "libfontconfig1", "libdbus-1-3", "libwayland-client0", "libwayland-cursor0", "libwayland-egl1", "libdecor-0-0", "libvulkan1"], cancellation);
    string version = release.Tag.Replace("-stable", string.Empty, StringComparison.Ordinal);
    await File.WriteAllTextAsync(Path.Combine(build.Payload, "version.txt"), version, cancellation);
    build.Component("godot", version);
});
