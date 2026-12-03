return await ScriptHost.Run(args, new ArchiveToolScript(
    "Python",
    "python",
    "cpython-*-install_only.tar.gz",
    version =>
    {
        string minor = string.Join('.', version.Split('.').Take(2));
        return new Dictionary<string, string> { ["python"] = "bin/python3", [$"python{minor}"] = $"bin/python{minor}", ["pip"] = "bin/pip3", [$"pip{minor}"] = $"bin/pip{minor}" };
    },
    [["python", "--version"], ["python", "-m", "pip", "--version"]]));
