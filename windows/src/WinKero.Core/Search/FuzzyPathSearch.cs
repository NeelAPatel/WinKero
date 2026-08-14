namespace WinKero.Core.Search;

public sealed record FuzzyMatch<T>(T Value, int Score);

public static class FuzzyPathSearch
{
    public static IReadOnlyList<FuzzyMatch<string>> Rank(string? query, IEnumerable<string> values, int limit = 100)
    {
        var q = (query ?? string.Empty).Trim();
        if (q.Length == 0)
            return values.Take(limit).Select(v => new FuzzyMatch<string>(v, 0)).ToArray();

        return values
            .Select(v => new FuzzyMatch<string>(v, Score(q, v)))
            .Where(m => m.Score > int.MinValue / 2)
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Value.Length)
            .ThenBy(m => m.Value, StringComparer.CurrentCultureIgnoreCase)
            .Take(Math.Max(1, limit))
            .ToArray();
    }

    public static int Score(string query, string candidate)
    {
        if (string.IsNullOrEmpty(query)) return 0;
        if (string.IsNullOrEmpty(candidate)) return int.MinValue;
        var q = query.AsSpan();
        var c = candidate.AsSpan();
        var qi = 0;
        var score = 0;
        var previousMatch = -2;
        for (var ci = 0; ci < c.Length && qi < q.Length; ci++)
        {
            if (char.ToUpperInvariant(c[ci]) != char.ToUpperInvariant(q[qi])) continue;
            score += 10;
            if (ci == previousMatch + 1) score += 8;
            if (ci == 0 || c[ci - 1] is '/' or '\\' or '-' or '_' or '.' or ' ') score += 12;
            previousMatch = ci;
            qi++;
        }
        if (qi != q.Length) return int.MinValue;

        var fileName = Path.GetFileName(candidate);
        if (fileName.StartsWith(query, StringComparison.OrdinalIgnoreCase)) score += 80;
        else if (fileName.Contains(query, StringComparison.OrdinalIgnoreCase)) score += 35;
        if (candidate.StartsWith(query, StringComparison.OrdinalIgnoreCase)) score += 30;
        score -= Math.Max(0, candidate.Length - query.Length) / 8;
        return score;
    }
}
