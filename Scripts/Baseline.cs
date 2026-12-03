// Trims a dpkg status file (/var/lib/dpkg/status of any Debian-based system) to the fields apt needs to resolve packages against it, for
// the baseline of a recipe. Run from the repo root.
//
//   dotnet run Scripts/Baseline.cs trim STATUS_FILE OUTPUT_FILE   write the installed packages of STATUS_FILE, trimmed, to OUTPUT_FILE

string[] arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
if (arguments is not ["trim", string source, string output])
{
    Console.Error.WriteLine("usage: dotnet run Scripts/Baseline.cs trim STATUS_FILE OUTPUT_FILE");
    return 2;
}

string[] keep = ["Package", "Status", "Priority", "Essential", "Architecture", "Multi-Arch", "Version", "Provides", "Depends", "Pre-Depends", "Conflicts", "Breaks", "Replaces", "Source"];
List<string> paragraphs = [];
foreach (string paragraph in File.ReadAllText(source).Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
{
    Dictionary<string, string> fields = [];
    string? current = null;
    foreach (string line in paragraph.Split('\n'))
    {
        if (line.StartsWith(' ') || line.StartsWith('\t'))
        {
            if (current is not null && fields.ContainsKey(current))
            {
                fields[current] += "\n" + line;
            }
        }
        else if (line.IndexOf(':') is int colon and > 0 && keep.Contains(line[..colon]))
        {
            current = line[..colon];
            fields[current] = line[(colon + 1)..].Trim();
        }
        else
        {
            current = null;
        }
    }

    if (fields.GetValueOrDefault("Status") == "install ok installed")
    {
        paragraphs.Add(string.Join('\n', keep.Where(fields.ContainsKey).Select(key => $"{key}: {fields[key]}")));
    }
}

File.WriteAllText(output, string.Join("\n\n", paragraphs) + "\n");
Console.WriteLine($"{paragraphs.Count} packages written");
return 0;
