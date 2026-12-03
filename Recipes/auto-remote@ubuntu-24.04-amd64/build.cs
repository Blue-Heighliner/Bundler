return await RecipeHost.Run(args, async (build, cancellation) =>
{
    string repository = "Markwardt-Labs/Auto-Remote";
    RecipeRelease release = await build.GitHub.Newest(repository, @"^v?(\d+\.\d+\.\d+)$", [@"^AutoRemote-Server-linux$", @"^AutoRemote-linux$", @"^THIRD-PARTY-NOTICES\.txt$"], cancellation);
    string[] targets = ["server/Markwardt.AutoRemote.Server", "desktop/Markwardt.AutoRemote.DesktopClient", "THIRD-PARTY-NOTICES.txt"];
    for (int index = 0; index < release.Assets.Count; index++)
    {
        await build.Web.Download(release.Assets[index].Url, Path.Combine(build.Payload, targets[index]), release.Assets[index].Hash, cancellation);
    }

    await build.Web.Download($"https://raw.githubusercontent.com/{repository}/{release.Tag}/LICENSE", Path.Combine(build.Payload, "LICENSE"), null, cancellation);
    File.Copy("assets/auto-remote.png", Path.Combine(build.Payload, "auto-remote.png"));
    await File.WriteAllTextAsync(Path.Combine(build.Payload, "version.txt"), release.Tag, cancellation);

    string icu = (await build.Apt.FindAll(@"libicu[0-9]+", cancellation)).LastOrDefault() ?? throw new InvalidOperationException("could not find the ICU library in the Ubuntu 24.04 archive");
    string ssl = (await build.Apt.FindAll(@"libssl[0-9]+(t64)?", cancellation)).LastOrDefault() ?? throw new InvalidOperationException("could not find the OpenSSL library in the Ubuntu 24.04 archive");
    await build.Apt.Download(Path.Combine(build.Payload, "debs"), [], ["libx11-6", "libxcursor1", "libxext6", "libxi6", "libxrandr2", "libxrender1", "libxkbcommon0", "libice6", "libsm6", "fontconfig", "libfontconfig1", "libgl1", "libegl1", "libvulkan1", "fonts-dejavu-core", icu, ssl], cancellation);

    build.Component("auto-remote-server", release.Tag);
    build.Component("auto-remote-client", release.Tag);
});
