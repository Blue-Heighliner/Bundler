return await ScriptHost.Run(args, new ArchiveToolScript(
    "OpenCode",
    "open-code",
    "opencode-*-linux-x64-baseline.tar.gz",
    version => new Dictionary<string, string> { ["opencode"] = "opencode" },
    [["opencode", "--version"]],
    strip: 0,
    probe: ["opencode", "--version"]));
