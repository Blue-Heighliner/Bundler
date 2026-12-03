return await ScriptHost.Run(args, new ArchiveToolScript(
    "Node.js",
    "node",
    "node-v*-linux-x64.tar.xz",
    version => new Dictionary<string, string> { ["node"] = "bin/node", ["npm"] = "bin/npm", ["npx"] = "bin/npx" },
    [["node", "--version"], ["npm", "--version"]]));
