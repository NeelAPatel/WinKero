using System.Text;

namespace WinKero.Core.Terminal;

/// <summary>Converts terminal output into inert text suitable for persistence and later display.</summary>
public static class TerminalHistorySanitizer
{
    private enum ParseState { Normal, Escape, Csi, StringControl, StringEscape }

    public static string ToPlainText(ReadOnlySpan<char> input)
    {
        if (input.IsEmpty) return string.Empty;
        var output = new StringBuilder(input.Length);
        var state = ParseState.Normal;

        for (var i = 0; i < input.Length; i++)
        {
            var ch = input[i];
            switch (state)
            {
                case ParseState.Normal:
                    if (ch == '\x1b') { state = ParseState.Escape; break; }
                    if (ch == '\r')
                    {
                        if (i + 1 < input.Length && input[i + 1] == '\n') break;
                        if (output.Length > 0 && output[^1] != '\n') output.Append('\n');
                        break;
                    }
                    if (ch == '\n' || ch == '\t') { output.Append(ch); break; }
                    if (ch == '\b')
                    {
                        if (output.Length > 0 && output[^1] != '\n') output.Length--;
                        break;
                    }
                    if (!char.IsControl(ch)) output.Append(ch);
                    break;

                case ParseState.Escape:
                    state = ch switch
                    {
                        '[' => ParseState.Csi,
                        ']' or 'P' or '_' or '^' => ParseState.StringControl,
                        _ => ParseState.Normal
                    };
                    break;

                case ParseState.Csi:
                    // ECMA-48 final bytes end a CSI sequence.
                    if (ch is >= '@' and <= '~') state = ParseState.Normal;
                    break;

                case ParseState.StringControl:
                    if (ch == '\a') state = ParseState.Normal;
                    else if (ch == '\x1b') state = ParseState.StringEscape;
                    break;

                case ParseState.StringEscape:
                    state = ch == '\\' ? ParseState.Normal : ch == '\x1b' ? ParseState.StringEscape : ParseState.StringControl;
                    break;
            }
        }

        return output.ToString();
    }
}

public sealed class BoundedTerminalHistoryBuffer
{
    private readonly int _maxLines;
    private readonly Queue<string> _lines = new();
    private readonly StringBuilder _partial = new();
    private readonly object _gate = new();

    public BoundedTerminalHistoryBuffer(int maxLines)
    {
        if (maxLines <= 0) throw new ArgumentOutOfRangeException(nameof(maxLines));
        _maxLines = maxLines;
    }

    public void Append(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        lock (_gate)
        {
            foreach (var ch in text)
            {
                if (ch == '\r') continue;
                if (ch == '\n')
                {
                    _lines.Enqueue(_partial.ToString());
                    _partial.Clear();
                    TrimCompletedLines();
                }
                else _partial.Append(ch);
            }
            // A partial line counts toward the retained line budget.
            while (_lines.Count + (_partial.Length > 0 ? 1 : 0) > _maxLines && _lines.Count > 0) _lines.Dequeue();
        }
    }

    public string GetText()
    {
        lock (_gate)
        {
            var values = _lines.ToList();
            if (_partial.Length > 0) values.Add(_partial.ToString());
            return string.Join('\n', values);
        }
    }

    private void TrimCompletedLines()
    {
        while (_lines.Count > _maxLines) _lines.Dequeue();
    }
}

public sealed record TerminalHistoryMatch(int LineNumber, string Text);

public static class TerminalHistorySearch
{
    public static IReadOnlyList<TerminalHistoryMatch> FindLines(string? text, string? query, int maxResults = 100)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(query) || maxResults <= 0) return [];
        var needle = query.Trim();
        var matches = new List<TerminalHistoryMatch>();
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (var i = lines.Length - 1; i >= 0 && matches.Count < maxResults; i--)
        {
            if (lines[i].Contains(needle, StringComparison.OrdinalIgnoreCase)) matches.Add(new TerminalHistoryMatch(i + 1, lines[i]));
        }
        return matches;
    }
}

public static class TerminalHistoryFileStore
{
    public static string Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return string.Empty;
        try { return File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return string.Empty; }
    }

    public static async Task<string> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return string.Empty;
        try { return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return string.Empty; }
    }

    public static async Task SaveAsync(string path, string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("History path is required.", nameof(path));
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("History path must include a directory.", nameof(path));
        Directory.CreateDirectory(directory);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllTextAsync(temp, text ?? string.Empty, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            if (File.Exists(path)) File.Move(temp, path, true);
            else File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp)) try { File.Delete(temp); } catch { }
        }
    }

    public static void PruneDirectory(string directory, long maxBytes)
    {
        if (maxBytes <= 0 || !Directory.Exists(directory)) return;
        var files = new DirectoryInfo(directory).EnumerateFiles("*.txt", SearchOption.TopDirectoryOnly)
            .OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        long retained = 0;
        foreach (var file in files)
        {
            if (retained + file.Length <= maxBytes) { retained += file.Length; continue; }
            try { file.Delete(); } catch { }
        }
    }
}
