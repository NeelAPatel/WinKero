namespace WinKero.Core.Git;

public sealed record GitLocalBranch(string Name, bool IsCurrent, string? Upstream, bool IsDefault);
public sealed record GitCommitInfo(string Hash, string ShortHash, string Author, DateTimeOffset? AuthoredAt, string Subject, IReadOnlyList<string> References);
public sealed record GitLineStats(int Added, int Deleted);

public static class GitOutputParser
{
    public static IReadOnlyList<GitLocalBranch> ParseBranches(string output, string? symbolicRemoteHead = null)
    {
        var defaultName = ParseDefaultBranch(symbolicRemoteHead);
        var result = new List<GitLocalBranch>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.TrimEnd('\r').Split('\0');
            if (fields.Length < 3 || string.IsNullOrWhiteSpace(fields[0])) continue;
            result.Add(new GitLocalBranch(fields[0], fields[1] == "*", string.IsNullOrWhiteSpace(fields[2]) ? null : fields[2], string.Equals(fields[0], defaultName, StringComparison.Ordinal)));
        }
        return result.OrderByDescending(b => b.IsCurrent).ThenByDescending(b => b.IsDefault).ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static IReadOnlyList<GitCommitInfo> ParseCommits(string output)
    {
        var result = new List<GitCommitInfo>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.TrimEnd('\r').Split('\0');
            if (fields.Length < 6 || fields[0].Length == 0) continue;
            DateTimeOffset? timestamp = DateTimeOffset.TryParse(fields[3], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var parsed) ? parsed : null;
            var refs = fields[5].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            result.Add(new GitCommitInfo(fields[0], fields[1], fields[2], timestamp, fields[4], refs));
        }
        return result;
    }

    public static GitLineStats ParseNumStat(string output)
    {
        long added = 0, deleted = 0;
        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split('\t');
            if (fields.Length < 3) continue;
            if (int.TryParse(fields[0], out var a)) added += a;
            if (int.TryParse(fields[1], out var d)) deleted += d;
        }
        return new(checked((int)Math.Min(int.MaxValue, added)), checked((int)Math.Min(int.MaxValue, deleted)));
    }

    private static string? ParseDefaultBranch(string? symbolic)
    {
        if (string.IsNullOrWhiteSpace(symbolic)) return null;
        var arrow = symbolic.IndexOf("->", StringComparison.Ordinal);
        var target = arrow >= 0 ? symbolic[(arrow + 2)..].Trim() : symbolic.Trim();
        var slash = target.LastIndexOf('/');
        return slash >= 0 && slash + 1 < target.Length ? target[(slash + 1)..] : target;
    }
}
