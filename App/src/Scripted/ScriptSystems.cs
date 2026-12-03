namespace BlueHeighliner.Bundler;

/// <summary>
/// The rules for what a bundle needs of a computer: how its id is built from it, how it is described and compared, and which of
/// several bundles of one name is the closest fit.
/// </summary>
internal interface IScriptSystems
{
    /// <summary>
    /// Builds the id of a bundle, <c>name@requirements</c>, from its name and what it needs. The requirements are the distribution with
    /// its release, the architecture and, when needed, the kernel: <c>node@debian-amd64</c>, <c>gimp@ubuntu-24.04-amd64</c>,
    /// <c>a2000@ubuntu-24.04-amd64-kernel-7.0.0-31</c>.
    /// </summary>
    /// <param name="name">The name of the bundle, such as <c>gimp</c>.</param>
    /// <param name="system">What it needs.</param>
    /// <returns>The id.</returns>
    /// <exception cref="InvalidDataException">The name or the requirements are not valid, with the reason.</exception>
    string Id(string name, ScriptSystem system);

    /// <summary>Describes what a bundle needs in words, such as <c>ubuntu 24.04 amd64</c>.</summary>
    /// <param name="system">What it needs.</param>
    /// <returns>The description.</returns>
    string Describe(ScriptSystem system);

    /// <summary>
    /// Tells how particular a bundle is on a computer: the nearer the distribution it names is to the computer's own (<c>ubuntu</c> on
    /// Ubuntu beats <c>debian</c>), and the more it says of release and kernel, the higher.
    /// </summary>
    /// <param name="required">What the bundle needs.</param>
    /// <param name="actual">The computer.</param>
    /// <returns>The score.</returns>
    int Specificity(ScriptSystem required, SystemFacts actual);

    /// <summary>Compares what a bundle needs with what this computer is.</summary>
    /// <param name="required">What the bundle needs.</param>
    /// <param name="actual">The computer.</param>
    /// <returns><see langword="null" /> when it fits, otherwise the first thing that does not.</returns>
    string? Mismatch(ScriptSystem required, SystemFacts actual);
}

/// <inheritdoc />
internal sealed partial class ScriptSystems : IScriptSystems
{
    private readonly string[] architectures = ["amd64", "arm64"];

    /// <inheritdoc />
    public string Id(string name, ScriptSystem system)
    {
        Validate(system);
        if (!ValuePattern().IsMatch(name))
        {
            throw new InvalidDataException($"'{name}' is not a bundle name (lower case letters, digits, dots and dashes)");
        }

        return $"{name}@{system.Distribution}{(system.Release is null ? string.Empty : "-" + system.Release)}-{system.Architecture}{(system.Kernel is null ? string.Empty : "-kernel-" + system.Kernel)}";
    }

    /// <inheritdoc />
    public string Describe(ScriptSystem system)
        => string.Join(' ', new[] { system.Distribution, system.Release, system.Architecture, system.Kernel is null ? null : "kernel " + system.Kernel }.OfType<string>());

    /// <inheritdoc />
    public int Specificity(ScriptSystem required, SystemFacts actual)
    {
        int place = IndexOf(actual, required.Distribution);
        return 2 + (place < 0 ? 0 : 10 * (actual.Lineage.Count - place)) + Segments(required.Release) + (required.Kernel is null ? 0 : 20 + Segments(required.Kernel));
    }

    /// <inheritdoc />
    public string? Mismatch(ScriptSystem required, SystemFacts actual)
    {
        if (required.Architecture != actual.Architecture)
        {
            return $"it needs {required.Architecture} and this computer is {actual.Architecture}";
        }

        int place = IndexOf(actual, required.Distribution);
        if (place < 0)
        {
            return $"it needs {required.Distribution} and this computer runs {(actual.Lineage.Count > 0 ? string.Join(" based on ", actual.Lineage.Take(2)) : "an unknown distribution")}";
        }

        if (required.Release is not null && (place != 0 || !Fits(required.Release, actual.Release)))
        {
            return place != 0
                ? $"it needs {required.Distribution} {required.Release} and this computer runs {actual.Distribution}, which is based on {required.Distribution} but numbers its releases differently"
                : $"it needs {required.Distribution} {required.Release} and this computer runs {actual.Release ?? "an unknown release"}";
        }

        return required.Kernel is not null && !Fits(required.Kernel, actual.Kernel) ? $"it needs kernel {required.Kernel} and this computer runs {actual.Kernel ?? "an unknown kernel"}" : null;
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9.-]*\z")]
    private static partial Regex ValuePattern();

    private void Validate(ScriptSystem system)
    {
        if (!architectures.Contains(system.Architecture))
        {
            throw new InvalidDataException($"'{system.Architecture}' is not an architecture a bundle can be for ({string.Join(", ", architectures)})");
        }

        foreach (string? value in new[] { system.Distribution, system.Release, system.Kernel }.Where(value => value is not null))
        {
            if (!ValuePattern().IsMatch(value!))
            {
                throw new InvalidDataException($"'{value}' is not valid in a bundle id (lower case letters, digits, dots and dashes)");
            }
        }
    }

    private int IndexOf(SystemFacts actual, string distribution)
    {
        for (int index = 0; index < actual.Lineage.Count; index++)
        {
            if (string.Equals(actual.Lineage[index], distribution, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private int Segments(string? value)
        => value is null ? 0 : value.Split('.', '-').Length;

    private bool Fits(string required, string? actual)
        => actual is not null && (string.Equals(required, actual, StringComparison.OrdinalIgnoreCase)
            || (actual.StartsWith(required, StringComparison.OrdinalIgnoreCase) && actual[required.Length] is '.' or '-'));
}
