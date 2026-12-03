namespace BlueHeighliner.Bundler;

/// <summary>
/// The people who use the computer, whom an install script sets things up for.
/// </summary>
internal interface IUsers
{
    /// <summary>
    /// Lists the accounts that belong to people: UID 1000 to 59999, with a login shell and a home folder under <c>/home</c> that exists.
    /// </summary>
    /// <returns>The account names.</returns>
    IReadOnlyList<string> Normal();
}

/// <inheritdoc />
internal sealed class Users : IUsers
{
    /// <inheritdoc />
    public IReadOnlyList<string> Normal()
    {
        List<string> users = [];
        foreach (string line in File.ReadLines("/etc/passwd"))
        {
            string[] fields = line.Split(':');
            if (fields.Length >= 7 && int.TryParse(fields[2], out int uid) && uid is >= 1000 and < 60000
                && !fields[6].EndsWith("nologin", StringComparison.Ordinal) && !fields[6].EndsWith("false", StringComparison.Ordinal)
                && fields[5].StartsWith("/home/", StringComparison.Ordinal) && Directory.Exists(fields[5]))
            {
                users.Add(fields[0]);
            }
        }

        return users;
    }
}
