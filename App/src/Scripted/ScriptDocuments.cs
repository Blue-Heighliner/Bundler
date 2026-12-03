namespace BlueHeighliner.Bundler;

/// <summary>
/// Reads and writes the JSON documents of recipes and recipe bundles.
/// </summary>
internal interface IScriptDocuments
{
    /// <summary>
    /// Tells whether a name is a recipe bundle id: <c>name@target</c> in lower case, which is safe to use as a file and folder name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>Whether it is one.</returns>
    bool IsId(string name);

    /// <summary>Reads a document.</summary>
    /// <typeparam name="T">The kind of document.</typeparam>
    /// <param name="text">The JSON.</param>
    /// <returns>The document.</returns>
    /// <exception cref="InvalidDataException">It is not JSON or lacks a required field.</exception>
    T Parse<T>(string text)
        where T : class;

    /// <summary>Writes a document.</summary>
    /// <typeparam name="T">The kind of document.</typeparam>
    /// <param name="document">The document.</param>
    /// <returns>The JSON.</returns>
    string Format<T>(T document)
        where T : class;
}

/// <inheritdoc />
internal sealed partial class ScriptDocuments : IScriptDocuments
{
    private readonly JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    /// <inheritdoc />
    public bool IsId(string name)
        => IdPattern().IsMatch(name);

    /// <inheritdoc />
    public T Parse<T>(string text)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, options) ?? throw new InvalidDataException("the document is empty");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }
    }

    /// <inheritdoc />
    public string Format<T>(T document)
        where T : class
        => JsonSerializer.Serialize(document, options) + "\n";

    [GeneratedRegex(@"^[a-z0-9][a-z0-9.-]*@[a-z0-9][a-z0-9.-]*\z")]
    private static partial Regex IdPattern();
}
