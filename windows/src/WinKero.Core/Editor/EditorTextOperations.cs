namespace WinKero.Core.Editor;

public static class EditorTextOperations
{
    public static IReadOnlyList<TextMatch> FindAll(string text, string query, bool matchCase)
    {
        if (string.IsNullOrEmpty(query)) return [];
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var matches = new List<TextMatch>();
        var index = 0;
        while (index <= text.Length - query.Length)
        {
            var found = text.IndexOf(query, index, comparison);
            if (found < 0) break;
            matches.Add(new TextMatch(found, query.Length));
            index = found + Math.Max(1, query.Length);
        }
        return matches;
    }

    public static ReplaceResult ReplaceAll(string text, string query, string replacement, bool matchCase)
    {
        var matches = FindAll(text, query, matchCase);
        if (matches.Count == 0) return new ReplaceResult(text, 0);
        var builder = new System.Text.StringBuilder(text.Length);
        var cursor = 0;
        foreach (var match in matches)
        {
            builder.Append(text, cursor, match.Index - cursor);
            builder.Append(replacement);
            cursor = match.Index + match.Length;
        }
        builder.Append(text, cursor, text.Length - cursor);
        return new ReplaceResult(builder.ToString(), matches.Count);
    }
}
