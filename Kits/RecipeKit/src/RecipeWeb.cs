namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// Reads web pages and downloads files for a build recipe. Downloads are kept in the cache, resumed when they were cut short, and
/// checked against the checksum the publisher states.
/// </summary>
public interface IRecipeWeb
{
    /// <summary>Reads a page as text.</summary>
    /// <param name="url">The address.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The text.</returns>
    /// <exception cref="HttpRequestException">The server did not answer with success.</exception>
    Task<string> GetString(string url, CancellationToken cancellation = default);

    /// <summary>Reads a page as JSON.</summary>
    /// <param name="url">The address.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The document.</returns>
    /// <exception cref="HttpRequestException">The server did not answer with success.</exception>
    Task<JsonNode> GetJson(string url, CancellationToken cancellation = default);

    /// <summary>Posts a JSON document and reads the JSON answer.</summary>
    /// <param name="url">The address.</param>
    /// <param name="body">The document to send.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="HttpRequestException">The server did not answer with success.</exception>
    Task<JsonNode> PostJson(string url, JsonNode body, CancellationToken cancellation = default);

    /// <summary>
    /// Downloads a file to a place in the payload, through the cache.
    /// </summary>
    /// <param name="url">The address.</param>
    /// <param name="destination">Where the file goes; its name is also its name in the cache.</param>
    /// <param name="hash">The checksum the publisher states as <c>sha256:HEX</c> or <c>sha512:HEX</c>, or <see langword="null" /> to take the file as it is.</param>
    /// <param name="cancellation">Stops the work when cancelled; a partial download is continued next time.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    /// <exception cref="InvalidOperationException">The file does not match its checksum.</exception>
    Task Download(string url, string destination, string? hash = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class RecipeWeb(HttpClient client, string cache, ICommandRunner runner, IScriptOutput output) : IRecipeWeb
{
    /// <inheritdoc />
    public async Task<string> GetString(string url, CancellationToken cancellation = default)
    {
        using HttpResponseMessage response = await client.GetAsync(url, cancellation);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellation);
    }

    /// <inheritdoc />
    public async Task<JsonNode> GetJson(string url, CancellationToken cancellation = default)
        => JsonNode.Parse(await GetString(url, cancellation)) ?? throw new InvalidOperationException($"{url} did not return JSON");

    /// <inheritdoc />
    public async Task<JsonNode> PostJson(string url, JsonNode body, CancellationToken cancellation = default)
    {
        using StringContent content = new(body.ToJsonString(), Encoding.UTF8, "application/json");
        using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = content };
        request.Headers.Accept.ParseAdd("application/json;api-version=7.1-preview.1");
        using HttpResponseMessage response = await client.SendAsync(request, cancellation);
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellation)) ?? throw new InvalidOperationException($"{url} did not return JSON");
    }

    /// <inheritdoc />
    public async Task Download(string url, string destination, string? hash = null, CancellationToken cancellation = default)
    {
        string cached = Path.Combine(cache, $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..16]}-{Path.GetFileName(destination)}");
        Directory.CreateDirectory(cache);
        if (File.Exists(cached) && await Matches(cached, hash, cancellation))
        {
            output.Info($"have {Path.GetFileName(destination)}");
        }
        else
        {
            await Fetch(url, cached, hash, cancellation);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        File.Delete(destination);
        if (!(await runner.Run(new() { FileName = "ln", Arguments = [cached, destination], Check = false }, cancellation)).Success)
        {
            File.Copy(cached, destination, overwrite: true);
        }
    }

    private async Task Fetch(string url, string cached, string? hash, CancellationToken cancellation)
    {
        string partial = cached + ".partial";
        output.Info($"downloading {Path.GetFileName(cached)[17..]}");
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await Transfer(url, partial, cancellation);
                break;
            }
            catch (Exception exception) when (attempt < 5 && exception is HttpRequestException or IOException)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellation);
            }
        }

        if (!await Matches(partial, hash, cancellation))
        {
            File.Delete(partial);
            throw new InvalidOperationException($"checksum mismatch for {url} (the partial file was removed, run the build again)");
        }

        File.Move(partial, cached, overwrite: true);
    }

    private async Task Transfer(string url, string partial, CancellationToken cancellation)
    {
        long have = File.Exists(partial) ? new FileInfo(partial).Length : 0;
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        if (have > 0)
        {
            request.Headers.Range = new(have, null);
        }

        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            return;
        }

        response.EnsureSuccessStatusCode();
        await using FileStream file = new(partial, response.StatusCode == System.Net.HttpStatusCode.PartialContent ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true);
        await using Stream body = await response.Content.ReadAsStreamAsync(cancellation);
        await body.CopyToAsync(file, 1 << 20, cancellation);
    }

    private async Task<bool> Matches(string path, string? hash, CancellationToken cancellation)
    {
        if (hash is null)
        {
            return true;
        }

        string[] parts = hash.Split(':', 2);
        if (parts.Length != 2 || parts[0] is not ("sha256" or "sha512"))
        {
            throw new FormatException($"unknown hash '{hash}'");
        }

        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        byte[] actual = parts[0] == "sha512" ? await SHA512.HashDataAsync(stream, cancellation) : await SHA256.HashDataAsync(stream, cancellation);
        return string.Equals(Convert.ToHexStringLower(actual), parts[1], StringComparison.OrdinalIgnoreCase);
    }
}
