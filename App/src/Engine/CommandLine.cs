namespace BlueHeighliner.Bundler;

/// <summary>
/// The command line of the app: list, build, install and uninstall without the window.
/// </summary>
internal interface ICommandLine
{
    /// <summary>
    /// Runs a command.
    /// </summary>
    /// <param name="arguments">The command line arguments.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The exit code: zero when the command worked.</returns>
    Task<int> Run(IReadOnlyList<string> arguments, CancellationToken cancellation = default);

    /// <summary>Gets the help text.</summary>
    string Help { get; }
}

/// <inheritdoc />
internal sealed class CommandLine(IBundleEngine engine, IBundleSigning signing, IByteSizes sizes, ILog log) : ICommandLine
{
    /// <inheritdoc />
    public string Help
        => """
            Bundler builds bundles on an online computer and installs them on an offline Debian-based computer.

              Bundler                       open the window
              Bundler list                  list the bundles
              Bundler build <bundle|all>    online computer: download the latest stable versions into <id>.bundle in the Bundles folder (or into
                                            <id>.bundle.001, .002 ... when --max-size is given and the bundle is bigger)
              Bundler install <bundle>      offline computer: install the bundle file found in the Bundles folder
              Bundler uninstall <bundle>    offline computer: remove what the bundle installed
              Bundler reinstall <bundle>    offline computer: uninstall the bundle (if installed) and install it again from its file
              Bundler key                   list the trusted keys
              Bundler key export <file>     online computer: write the public key of this computer's signing key, to bring to offline computers
              Bundler key trust <file> [name]
                                            offline computer: trust the bundles signed with this public key
              Bundler key rename <key> <name>
              Bundler key untrust <key>     <key> is a key's name or fingerprint

            Bundles are signed when built. Installing one that no trusted key verifies warns and asks first. Bring the public key over
            separately from the bundles, once.

            Options: -y, --yes        do not ask for confirmation (a bundle without a verified signature is then refused)
                     --allow-unverified  install bundles without a verified signature after warning, without asking
                     --bundles PATH   use this folder for the bundle files instead of "Bundles" next to the app
                     --recipes PATH   use this folder for the bundle recipes instead of "Recipes" next to the app
                     --max-size SIZE  build: no bundle file gets bigger than SIZE (4000000000, 4G, 700M, 4GiB; at least 1M); a bigger
                                      bundle is cut into parts of exactly SIZE, the last one holding the rest. Installs read the
                                      parts of a bundle in the Bundles folder like one file.

            The app always runs as root (it starts itself again through sudo when needed), so what it keeps is in root's app data folder.
            """;

    /// <inheritdoc />
    public async Task<int> Run(IReadOnlyList<string> arguments, CancellationToken cancellation = default)
    {
        string command = arguments.Count > 0 ? arguments[0] : "help";
        bool yes = false;
        bool allowUnverified = false;
        long? maxSize = null;
        List<string> names = [];
        for (int index = 1; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "-y" or "--yes":
                    yes = true;
                    break;
                case "--allow-unverified":
                    allowUnverified = true;
                    break;
                case { } sizeOption when sizeOption == "--max-size" || sizeOption.StartsWith("--max-size=", StringComparison.Ordinal):
                    string? value = sizeOption == "--max-size" ? (index + 1 < arguments.Count ? arguments[++index] : null) : sizeOption["--max-size=".Length..];
                    try
                    {
                        maxSize = sizes.Parse(value) ?? throw new FormatException("--max-size needs a size (examples: 4000000000, 4G, 700M)");
                    }
                    catch (FormatException exception)
                    {
                        log.Error(exception.Message);
                        return 2;
                    }

                    break;
                case { } option when option.StartsWith('-'):
                    log.Error($"unknown option {option}");
                    return 2;
                default:
                    names.Add(arguments[index]);
                    break;
            }
        }

        try
        {
            switch (command)
            {
                case "list" or "ls":
                    Print(engine.List());
                    PrintUnusable(engine.Unusable());
                    return 0;
                case "key" or "keys":
                    return Keys(names, yes);
                case "build":
                    return await Required(names, command, async () => await engine.Build(names, maxSize, cancellation));
                case "install" or "uninstall" or "remove" or "reinstall":
                    return await Required(names, command, () => Change(command, names, yes, allowUnverified, cancellation));
                case "help" or "-h" or "--help":
                    Console.Error.WriteLine(Help);
                    return 0;
                default:
                    log.Error($"unknown command '{command}'");
                    Console.Error.WriteLine(Help);
                    return 2;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            log.Warn("cancelled");
            return 130;
        }
        catch (Exception exception)
        {
            log.Error(exception.Message);
            return 1;
        }
    }

    private async Task<int> Required(List<string> names, string command, Func<Task> work)
    {
        if (names.Count == 0)
        {
            log.Error($"usage: {command} <bundle>");
            return 2;
        }

        await work();
        return 0;
    }

    private Task Change(string command, List<string> names, bool yes, bool allowUnverified, CancellationToken cancellation)
    {
        RunOptions options = new() { Confirm = yes ? null : Ask, ConfirmUnverified = allowUnverified ? _ => Task.FromResult(true) : yes ? null : Ask };
        return command switch
        {
            "install" => engine.Install(names, options, cancellation),
            "reinstall" => engine.Reinstall(names, options, cancellation),
            _ => engine.Uninstall(names, options, cancellation),
        };
    }

    private int Keys(List<string> arguments, bool yes)
    {
        switch (arguments)
        {
            case []:
                IReadOnlyList<TrustedKey> trusted = signing.Trusted();
                Console.Out.WriteLine(trusted.Count == 0 ? "This computer trusts no key, so no bundle's signature verifies here." : "Trusted keys:");
                int widest = trusted.Select(key => key.Name.Length).Append(4).Max();
                foreach (TrustedKey key in trusted)
                {
                    Console.Out.WriteLine($"  {key.Name.PadRight(widest)}  {key.Fingerprint}{(key.IsOwn ? "  (this computer's)" : string.Empty)}");
                }

                return 0;
            case ["export", string file]:
                string publicKey = signing.PublicKey();
                File.WriteAllText(file, publicKey);
                TrustedKey own = signing.Read(publicKey);
                Console.Out.WriteLine($"Wrote the public key to {Path.GetFullPath(file)}\nName: {own.Name}\nFingerprint: {own.Fingerprint}");
                return 0;
            case ["trust", string file, .. { Count: <= 1 } rest]:
                string offered = File.ReadAllText(file);
                TrustedKey shown = signing.Read(offered);
                Console.Error.WriteLine($"Name: {(rest.Count == 1 ? rest[0] : shown.Name)}\nFingerprint: {shown.Fingerprint}");
                if (!yes && !Ask("Trust the bundles signed with this key? Compare the fingerprint with the one the build computer shows.").GetAwaiter().GetResult())
                {
                    log.Warn("the key is not trusted");
                    return 1;
                }

                TrustedKey added = signing.Trust(offered, rest.Count == 1 ? rest[0] : null);
                Console.Out.WriteLine($"Trusted {added.Name} ({added.Fingerprint})");
                return 0;
            case ["rename", string which, string name]:
                if (Find(which) is not TrustedKey renamed)
                {
                    return 1;
                }

                signing.Rename(renamed.Fingerprint, name);
                Console.Out.WriteLine($"Renamed {renamed.Name} to {signing.Trusted().First(key => key.Fingerprint == renamed.Fingerprint).Name}");
                return 0;
            case ["untrust", string which]:
                if (Find(which) is not TrustedKey removed)
                {
                    return 1;
                }

                signing.Untrust(removed.Fingerprint);
                Console.Out.WriteLine($"No longer trusted: {removed.Name} ({removed.Fingerprint})");
                return 0;
            default:
                log.Error("usage: key | key export <file> | key trust <file> [name] | key rename <key> <name> | key untrust <key>");
                return 2;
        }
    }

    private TrustedKey? Find(string which)
    {
        List<TrustedKey> found = [.. signing.Trusted().Where(key => key.Fingerprint == which || key.Name.Equals(which, StringComparison.OrdinalIgnoreCase))];
        if (found.Count == 1)
        {
            return found[0];
        }

        log.Error(found.Count == 0 ? $"{which} is not a trusted key" : $"several keys are named {which}, give the fingerprint");
        return null;
    }

    private void PrintUnverified(IReadOnlyList<BundleStatus> rows)
    {
        foreach (IGrouping<string, BundleStatus> group in rows.Where(row => row.SignatureWarning is not null).GroupBy(row => row.SignatureWarning!))
        {
            Console.Out.WriteLine($"\nWARNING: UNVERIFIED, because {group.Key}:");
            foreach (BundleStatus row in group)
            {
                Console.Out.WriteLine($"    {row.Name}");
            }
        }
    }

    private void PrintUnusable(IReadOnlyList<UnusableFile> unusable)
    {
        if (unusable.Count == 0)
        {
            return;
        }

        Console.Out.WriteLine("Files in the Bundles folder that cannot be installed:");
        foreach (IGrouping<string, UnusableFile> group in unusable.GroupBy(file => file.Reason))
        {
            Console.Out.WriteLine($"  {char.ToUpperInvariant(group.Key[0])}{group.Key[1..]}:");
            foreach (UnusableFile file in group)
            {
                Console.Out.WriteLine($"    {file.File}");
            }
        }

        Console.Out.WriteLine();
    }

    private Task<bool> Ask(string question)
    {
        Console.Error.Write($"{question} [y/N] ");
        string? answer = Console.In.ReadLine();
        return Task.FromResult(answer is { Length: > 0 } && char.ToLowerInvariant(answer[0]) == 'y');
    }

    private void Print(IReadOnlyList<BundleStatus> rows)
    {
        string[] modified = [.. rows.Select(row => row.FileModified is DateTime time ? time.ToString("yyyy-MM-dd HH:mm") + (row.FileCount > 1 ? $" ({row.FileCount} parts)" : string.Empty) + (row.FileProblem is not null ? " INCOMPLETE" : string.Empty) + (row.SignatureWarning is not null ? " UNVERIFIED" : string.Empty) : "-")];
        int file = modified.Select(text => text.Length).Append(11).Max();
        int name = rows.Select(row => row.Name.Length).Append(4).Max();
        int target = rows.Select(row => row.Target.Length).Append(6).Max();
        Console.Out.WriteLine($"\n{"NAME".PadRight(name)} {"STATE",-10} {"TARGET".PadRight(target)} {"BUNDLE FILE".PadRight(file)} {"NEEDS",-6} DESCRIPTION");
        for (int index = 0; index < rows.Count; index++)
        {
            BundleStatus row = rows[index];
            string state = row.State switch
            {
                BundleStanding.NotBuilt => "not built",
                BundleStanding.Available => "available",
                BundleStanding.Outdated => "outdated",
                _ => "installed",
            };
            Console.Out.WriteLine($"{row.Name.PadRight(name)} {state,-10} {row.Target.PadRight(target)} {modified[index].PadRight(file)} {(row.Requires.Count > 0 ? string.Join(',', row.Requires) : "-"),-6} {row.Description}");
        }

        PrintUnverified(rows);
        Console.Out.WriteLine("\ninstalled: on this computer   outdated: installed, but a newer bundle file is there (reinstall)   available: built, ready to install   not built: run \"build <name>\" on an online computer\n");
    }
}
