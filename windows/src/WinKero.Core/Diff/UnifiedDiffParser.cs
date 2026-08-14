using System.Text.RegularExpressions;

namespace WinKero.Core.Diff;

public static partial class UnifiedDiffParser
{
    [GeneratedRegex("^@@ -(?<os>\\d+)(?:,(?<oc>\\d+))? \\+(?<ns>\\d+)(?:,(?<nc>\\d+))? @@(?<tail>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex HunkHeaderRegex();

    public static DiffDocument Parse(string? text)
    {
        var files = new List<DiffFile>();
        FileBuilder? current = null;
        HunkBuilder? hunk = null;

        foreach (var line in (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                FlushHunk(); FlushFile();
                current = new FileBuilder();
                var pair = ParseDiffGitPaths(line[11..]);
                current.OldPath = pair.oldPath;
                current.NewPath = pair.newPath;
                continue;
            }
            if (current is null) continue;

            if (line.StartsWith("rename from ", StringComparison.Ordinal)) { current.OldPath = line[12..]; current.IsRename = true; continue; }
            if (line.StartsWith("rename to ", StringComparison.Ordinal)) { current.NewPath = line[10..]; current.IsRename = true; continue; }
            if (line.StartsWith("new file mode ", StringComparison.Ordinal)) { current.IsNewFile = true; continue; }
            if (line.StartsWith("deleted file mode ", StringComparison.Ordinal)) { current.IsDeletedFile = true; continue; }
            if (line.StartsWith("Binary files ", StringComparison.Ordinal) || line.StartsWith("GIT binary patch", StringComparison.Ordinal)) { current.IsBinary = true; continue; }
            if (line.StartsWith("--- ", StringComparison.Ordinal)) { current.OldPath = NormalizePatchPath(line[4..]); continue; }
            if (line.StartsWith("+++ ", StringComparison.Ordinal)) { current.NewPath = NormalizePatchPath(line[4..]); continue; }

            var match = HunkHeaderRegex().Match(line);
            if (match.Success)
            {
                FlushHunk();
                hunk = new HunkBuilder(
                    ParseInt(match, "os", 0), ParseInt(match, "oc", 1),
                    ParseInt(match, "ns", 0), ParseInt(match, "nc", 1), line);
                continue;
            }

            if (hunk is null) continue;

            // Split('\n') leaves an empty terminator when the diff ends with a newline.
            // Real blank diff lines still carry a context/add/remove prefix, so ignore this raw empty line.
            if (line.Length == 0) continue;

            // Split('\n') leaves an empty terminator when the diff ends with a newline.
            // Real blank diff lines still carry a context/add/remove prefix, so ignore this raw empty line.
            if (line.Length == 0) continue;
            if (line == "\\ No newline at end of file")
            {
                hunk.Lines.Add(new DiffLine(DiffLineKind.NoNewlineMarker, line, null, null));
                continue;
            }
            if (line.StartsWith('+') && !line.StartsWith("+++", StringComparison.Ordinal))
            {
                hunk.Lines.Add(new DiffLine(DiffLineKind.Added, line[1..], null, hunk.NewLine++));
            }
            else if (line.StartsWith('-') && !line.StartsWith("---", StringComparison.Ordinal))
            {
                hunk.Lines.Add(new DiffLine(DiffLineKind.Removed, line[1..], hunk.OldLine++, null));
            }
            else
            {
                var content = line.StartsWith(' ') ? line[1..] : line;
                hunk.Lines.Add(new DiffLine(DiffLineKind.Context, content, hunk.OldLine++, hunk.NewLine++));
            }
        }

        FlushHunk(); FlushFile();
        return new DiffDocument(files);

        void FlushHunk()
        {
            if (hunk is null || current is null) return;
            current.Hunks.Add(hunk.Build());
            hunk = null;
        }
        void FlushFile()
        {
            if (current is null) return;
            files.Add(current.Build());
            current = null;
        }
    }

    private static int ParseInt(Match match, string group, int fallback) => int.TryParse(match.Groups[group].Value, out var value) ? value : fallback;

    private static string NormalizePatchPath(string path)
    {
        if (path == "/dev/null") return path;
        return path.Length > 2 && path[1] == '/' && (path[0] == 'a' || path[0] == 'b') ? path[2..] : path;
    }

    private static (string? oldPath, string? newPath) ParseDiffGitPaths(string value)
    {
        // Git quotes paths with unusual characters. Rename headers later provide canonical paths;
        // for the common unquoted case split at " b/" so spaces inside the old name are retained.
        var marker = value.IndexOf(" b/", StringComparison.Ordinal);
        if (marker < 0) return (null, null);
        var oldPath = value[..marker];
        var newPath = value[(marker + 1)..];
        return (NormalizePatchPath(oldPath), NormalizePatchPath(newPath));
    }

    private sealed class FileBuilder
    {
        public string? OldPath;
        public string? NewPath;
        public bool IsRename;
        public bool IsBinary;
        public bool IsNewFile;
        public bool IsDeletedFile;
        public readonly List<DiffHunk> Hunks = [];
        public DiffFile Build() => new() { OldPath = OldPath, NewPath = NewPath, IsRename = IsRename, IsBinary = IsBinary, IsNewFile = IsNewFile, IsDeletedFile = IsDeletedFile, Hunks = Hunks.ToArray() };
    }

    private sealed class HunkBuilder
    {
        private readonly int _oldStart;
        private readonly int _oldCount;
        private readonly int _newStart;
        private readonly int _newCount;
        private readonly string _header;

        public HunkBuilder(int oldStart, int oldCount, int newStart, int newCount, string header)
        {
            _oldStart = oldStart;
            _oldCount = oldCount;
            _newStart = newStart;
            _newCount = newCount;
            _header = header;

            OldLine = oldStart;
            NewLine = newStart;
        }

        public int OldLine;
        public int NewLine;
        public readonly List<DiffLine> Lines = [];

        public DiffHunk Build() =>
            new(_oldStart, _oldCount, _newStart, _newCount, _header, Lines.ToArray());
    }
}
