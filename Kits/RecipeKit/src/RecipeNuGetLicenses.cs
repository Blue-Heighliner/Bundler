namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// Reads the licenses of the packages of a NuGet feed.
/// </summary>
internal interface IRecipeNuGetLicenses
{
    /// <summary>Reads the license of every package in a feed folder.</summary>
    /// <param name="feed">The feed folder.</param>
    /// <param name="reviewedText">The packages a person read and allowed: lines of id, tab, license (comment lines start with <c>#</c>).</param>
    /// <returns>One row per package version, <c>OK</c> or <c>REVIEW</c>.</returns>
    IReadOnlyList<RecipeLicense> Report(string feed, string reviewedText);

    /// <summary>Lists rows as the lines of a licenses file: id, version, status, license.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The text.</returns>
    string Format(IEnumerable<RecipeLicense> rows);
}

/// <inheritdoc />
internal sealed class RecipeNuGetLicenses(IRecipeLicenses licenses) : IRecipeNuGetLicenses
{
    /// <inheritdoc />
    public IReadOnlyList<RecipeLicense> Report(string feed, string reviewedText)
    {
        Dictionary<string, string> reviewed = Reviewed(reviewedText);
        List<RecipeLicense> rows = [];
        foreach (string path in Directory.EnumerateFiles(feed, "*.nupkg", SearchOption.AllDirectories))
        {
            RecipeLicense row = Read(path);
            rows.Add(row.NeedsReview && reviewed.TryGetValue(row.Id.ToLowerInvariant(), out string? license) ? row with { Status = "OK", License = license + " (reviewed)" } : row);
        }

        return rows.OrderBy(row => row.Id, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Version, StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc />
    public string Format(IEnumerable<RecipeLicense> rows)
        => string.Concat(rows.Select(row => $"{row.Id}\t{row.Version}\t{row.Status}\t{row.License}\n"));

    private Dictionary<string, string> Reviewed(string text)
    {
        Dictionary<string, string> reviewed = [];
        foreach (string line in text.Split('\n'))
        {
            string[] fields = line.Split('\t');
            if (!line.StartsWith('#') && fields.Length >= 2)
            {
                reviewed[fields[0].ToLowerInvariant()] = fields[1];
            }
        }

        return reviewed;
    }

    private RecipeLicense Read(string nupkg)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(nupkg);
            ZipArchiveEntry? spec = zip.Entries.FirstOrDefault(entry => entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase) && !entry.FullName.Contains('/'));
            if (spec is null)
            {
                return new(Path.GetFileName(nupkg), string.Empty, "REVIEW", "package could not be read");
            }

            using Stream stream = spec.Open();
            System.Xml.Linq.XElement metadata = System.Xml.Linq.XDocument.Load(stream).Root!.Elements().First(element => element.Name.LocalName == "metadata");
            string Value(string name) => metadata.Elements().FirstOrDefault(element => element.Name.LocalName == name)?.Value.Trim() ?? string.Empty;
            System.Xml.Linq.XElement? license = metadata.Elements().FirstOrDefault(element => element.Name.LocalName == "license");
            string id = Value("id");
            string version = Value("version");
            if (license?.Attribute("type")?.Value == "expression")
            {
                string expression = license.Value.Trim();
                return new(id, version, licenses.IsPermissive(expression) ? "OK" : "REVIEW", expression);
            }

            if (license is not null)
            {
                return new(id, version, "REVIEW", "license file " + license.Value.Trim());
            }

            string url = Value("licenseUrl");
            return new(id, version, "REVIEW", "license URL " + (url.Length > 0 ? url : "none declared"));
        }
        catch (Exception exception) when (exception is InvalidDataException or System.Xml.XmlException)
        {
            return new(Path.GetFileName(nupkg), string.Empty, "REVIEW", "package could not be read");
        }
    }
}
