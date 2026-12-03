namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Changes the settings in JSON files the way editors write them (comments and trailing commas allowed), keeping a backup of a file
/// that was not strict JSON before the first change.
/// </summary>
public interface IScriptJson
{
    /// <summary>Sets top-level keys of a JSON object file, creating the file when it is missing.</summary>
    /// <param name="path">The file.</param>
    /// <param name="updates">The keys and values to set.</param>
    /// <param name="skipWhenPresent">A key that, when the file has it, leaves the file alone.</param>
    /// <returns><see langword="true" /> when the file changed.</returns>
    /// <exception cref="InvalidOperationException">The file is not a JSON object or cannot be parsed; it is not changed.</exception>
    bool Set(string path, JsonObject updates, string? skipWhenPresent = null);

    /// <summary>
    /// Removes the keys whose value is still the one an install set, and the file when nothing else is left in it. A file that cannot be
    /// parsed is left alone.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="expected">The keys and values the install set.</param>
    /// <returns><see langword="true" /> when the file changed.</returns>
    bool Unset(string path, JsonObject expected);
}

/// <inheritdoc />
internal sealed class ScriptJson : IScriptJson
{
    private readonly JsonDocumentOptions lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private readonly JsonSerializerOptions output = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <inheritdoc />
    public bool Set(string path, JsonObject updates, string? skipWhenPresent = null)
    {
        JsonObject data = Load(path);
        if (skipWhenPresent is not null && data.ContainsKey(skipWhenPresent))
        {
            return false;
        }

        JsonObject merged = (JsonObject)data.DeepClone();
        foreach ((string key, JsonNode? value) in updates)
        {
            merged[key] = value?.DeepClone();
        }

        if (File.Exists(path) && JsonNode.DeepEquals(data, merged))
        {
            return false;
        }

        Save(path, merged);
        return true;
    }

    /// <inheritdoc />
    public bool Unset(string path, JsonObject expected)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        JsonObject data;
        try
        {
            data = Load(path);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        bool changed = false;
        foreach ((string key, JsonNode? value) in expected)
        {
            if (data.TryGetPropertyValue(key, out JsonNode? have) && JsonNode.DeepEquals(have, value))
            {
                data.Remove(key);
                changed = true;
            }
        }

        if (changed)
        {
            Save(path, data);
        }

        return changed;
    }

    private JsonObject Load(string path)
    {
        if (!File.Exists(path) || string.IsNullOrWhiteSpace(File.ReadAllText(path)))
        {
            return new();
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(path), null, lenient) as JsonObject ?? throw new InvalidOperationException($"{path} is not a JSON object; not changed");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"{path} could not be parsed ({exception.Message}); not changed");
        }
    }

    private void Save(string path, JsonObject data)
    {
        if (data.Count == 0 && File.Exists(path))
        {
            File.Delete(path);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string backup = path + ".bundler.bak";
        if (File.Exists(path) && !File.Exists(backup) && !IsStrict(File.ReadAllText(path)))
        {
            File.Copy(path, backup);
        }

        File.WriteAllText(path, data.ToJsonString(output) + "\n");
    }

    private bool IsStrict(string text)
    {
        try
        {
            JsonNode.Parse(text);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
