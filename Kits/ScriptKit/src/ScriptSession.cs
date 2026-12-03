namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Answers one run of an install script: reads the command line Bundler passed, does the verb and ends with a result message.
/// </summary>
internal interface IScriptSession
{
    /// <summary>
    /// Runs the verb on the command line: <c>info</c>, or <c>install</c> or <c>uninstall</c> with <c>--records FOLDER</c>, optionally
    /// <c>--payload FOLDER</c> and any number of <c>--user NAME</c>.
    /// </summary>
    /// <param name="arguments">The command line.</param>
    /// <param name="script">The script.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The exit code: zero when the work succeeded.</returns>
    Task<int> Run(IReadOnlyList<string> arguments, IInstallScript script, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ScriptSession(IScriptOutput output) : IScriptSession
{
    private readonly int protocol = 1;

    /// <inheritdoc />
    public async Task<int> Run(IReadOnlyList<string> arguments, IInstallScript script, CancellationToken cancellation = default)
    {
        try
        {
            string verb = arguments.Count > 0 ? arguments[0] : string.Empty;
            if (verb == "info")
            {
                output.Protocol(protocol);
                output.Result(true);
                return 0;
            }

            if (verb is not ("install" or "uninstall"))
            {
                throw new InvalidOperationException($"this script does not know the action '{verb}'");
            }

            ScriptContext context = Context(arguments);
            await (verb == "install" ? script.Install(context, cancellation) : script.Uninstall(context, cancellation));
            output.Result(true);
            return 0;
        }
        catch (Exception exception)
        {
            output.Result(false, exception.Message);
            return 1;
        }
    }

    private ScriptContext Context(IReadOnlyList<string> arguments)
    {
        string? payload = null;
        string? records = null;
        List<string> users = [];
        for (int index = 1; index < arguments.Count; index += 2)
        {
            string value = index + 1 < arguments.Count ? arguments[index + 1] : throw new InvalidOperationException($"{arguments[index]} needs a value");
            switch (arguments[index])
            {
                case "--payload":
                    payload = value;
                    break;
                case "--records":
                    records = value;
                    break;
                case "--user":
                    users.Add(value);
                    break;
                default:
                    throw new InvalidOperationException($"this script does not know the option '{arguments[index]}'");
            }
        }

        CommandRunner commands = new(output);
        ToolVersions versions = new();
        ScriptJson json = new();
        ScriptUsers home = new(commands, json);
        Systemd systemd = new(commands);
        return new()
        {
            Payload = payload,
            Records = new ScriptRecords(records ?? throw new InvalidOperationException("--records is missing")),
            Users = users,
            Output = output,
            Commands = commands,
            Apt = new AptPackages(commands, new DebianVersions(), output),
            Decisions = new InstallDecisions(versions, output),
            Tools = new ToolSetup(commands, versions, output),
            Systemd = systemd,
            Accounts = new SystemAccounts(commands),
            Files = new ScriptFiles(),
            Home = home,
            Json = json,
            Feed = new NuGetFeed(home),
            Models = new OllamaModels(commands, versions, systemd, output),
        };
    }
}
