namespace WinKero.Core.Git;

public static class GitPorcelainV2Parser
{
    public static GitStatusSnapshot Parse(string raw)
    {
        raw ??= string.Empty;
        var branch = new GitBranchInfo();
        var files = new List<GitFileStatus>();
        var chunks = raw.Split('\0');

        for (var chunkIndex = 0; chunkIndex < chunks.Length; chunkIndex++)
        {
            var chunk = chunks[chunkIndex];
            if (chunk.Length == 0) continue;
            var lines = chunk.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
            foreach (var rawLine in lines)
            {
                var line = rawLine;
                if (line.Length == 0) continue;
                if (line[0] == '#')
                {
                    branch = ParseHeader(branch, line);
                    continue;
                }

                switch (line[0])
                {
                    case '1':
                        files.Add(ParseOrdinary(line));
                        break;
                    case '2':
                    {
                        var originalPath = chunkIndex + 1 < chunks.Length ? chunks[++chunkIndex] : null;
                        if (originalPath is null) throw new FormatException("Rename/copy record is missing its original path NUL field.");
                        files.Add(ParseRename(line, originalPath.TrimEnd('\r', '\n')));
                        break;
                    }
                    case 'u':
                        files.Add(ParseConflict(line));
                        break;
                    case '?':
                        files.Add(new GitFileStatus { Path = line.Length > 2 ? line[2..] : string.Empty, XY = "??", IsUntracked = true });
                        break;
                    case '!':
                        files.Add(new GitFileStatus { Path = line.Length > 2 ? line[2..] : string.Empty, XY = "!!", IsIgnored = true });
                        break;
                    default:
                        throw new FormatException($"Unknown porcelain v2 record: {line}");
                }
            }
        }

        return new GitStatusSnapshot(branch, files);
    }

    private static GitBranchInfo ParseHeader(GitBranchInfo branch, string line)
    {
        const string oid = "# branch.oid ";
        const string head = "# branch.head ";
        const string upstream = "# branch.upstream ";
        const string ab = "# branch.ab ";
        if (line.StartsWith(oid, StringComparison.Ordinal)) return branch with { ObjectId = line[oid.Length..] };
        if (line.StartsWith(head, StringComparison.Ordinal)) return branch with { Head = line[head.Length..] };
        if (line.StartsWith(upstream, StringComparison.Ordinal)) return branch with { Upstream = line[upstream.Length..] };
        if (line.StartsWith(ab, StringComparison.Ordinal))
        {
            var fields = line[ab.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var ahead = fields.Length > 0 && int.TryParse(fields[0].TrimStart('+'), out var a) ? a : 0;
            var behind = fields.Length > 1 && int.TryParse(fields[1].TrimStart('-'), out var b) ? b : 0;
            return branch with { Ahead = ahead, Behind = behind };
        }
        return branch;
    }

    private static GitFileStatus ParseOrdinary(string line)
    {
        var f = line.Split(' ', 9, StringSplitOptions.None);
        if (f.Length < 9) throw new FormatException($"Malformed ordinary porcelain v2 record: {line}");
        return FromXY(f[8], f[1]);
    }

    private static GitFileStatus ParseRename(string line, string originalPath)
    {
        var f = line.Split(' ', 10, StringSplitOptions.None);
        if (f.Length < 10) throw new FormatException($"Malformed rename/copy porcelain v2 record: {line}");
        var xy = f[1];
        var score = f[8];
        return FromXY(f[9], xy) with
        {
            OriginalPath = originalPath,
            IsRenamed = score.StartsWith('R') || xy.Contains('R'),
            IsCopied = score.StartsWith('C') || xy.Contains('C')
        };
    }

    private static GitFileStatus ParseConflict(string line)
    {
        var f = line.Split(' ', 11, StringSplitOptions.None);
        if (f.Length < 11) throw new FormatException($"Malformed unmerged porcelain v2 record: {line}");
        return FromXY(f[10], f[1]) with { IsConflict = true };
    }

    private static GitFileStatus FromXY(string path, string xy)
        => new()
        {
            Path = path,
            XY = xy,
            IsConflict = xy.Contains('U'),
            IsRenamed = xy.Contains('R'),
            IsCopied = xy.Contains('C')
        };
}
