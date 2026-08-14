using WinKero.Core.Git;

namespace WinKero.Core.Files;

public static class FileTreeService
{
    public static Task<FileTreeNode> BuildSnapshotAsync(string rootPath, GitStatusSnapshot? gitStatus, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rootPath)) throw new ArgumentException("Project root is required.", nameof(rootPath));
        var root = Path.GetFullPath(rootPath);
        return Task.Run(() => Build(root, root, CreateStatusMap(gitStatus), cancellationToken), cancellationToken);
    }

    private static FileTreeNode Build(string root, string path, IReadOnlyDictionary<string, FileGitState> statusMap, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var isDirectory = Directory.Exists(path);
        var relative = Path.GetRelativePath(root, path);
        if (relative == ".") relative = string.Empty;
        var normalizedRelative = Normalize(relative);
        var attrs = GetAttributesSafe(path);
        var reparse = (attrs & FileAttributes.ReparsePoint) != 0;
        var children = new List<FileTreeNode>();

        if (isDirectory && !reparse)
        {
            IEnumerable<string> entries;
            try { entries = Directory.EnumerateFileSystemEntries(path); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException) { entries = []; }

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();
                if (string.Equals(Path.GetFileName(entry), ".git", StringComparison.OrdinalIgnoreCase)) continue;
                children.Add(Build(root, entry, statusMap, ct));
            }
            children.Sort((a, b) =>
            {
                var dir = b.IsDirectory.CompareTo(a.IsDirectory);
                return dir != 0 ? dir : StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
            });
        }

        var state = statusMap.TryGetValue(normalizedRelative, out var exact) ? exact : Aggregate(children);
        return new FileTreeNode
        {
            Name = string.IsNullOrEmpty(relative) ? Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) : Path.GetFileName(path),
            FullPath = path,
            RelativePath = normalizedRelative,
            IsDirectory = isDirectory,
            IsReparsePoint = reparse,
            GitState = state,
            Children = children
        };
    }

    private static Dictionary<string, FileGitState> CreateStatusMap(GitStatusSnapshot? status)
    {
        var result = new Dictionary<string, FileGitState>(StringComparer.OrdinalIgnoreCase);
        if (status is null) return result;
        foreach (var file in status.Files)
        {
            var state = file.IsConflict ? FileGitState.Conflict
                : file.IsIgnored ? FileGitState.Ignored
                : file.IsUntracked ? FileGitState.Untracked
                : file.HasIndexChanges && file.HasWorkTreeChanges ? FileGitState.Mixed
                : file.HasIndexChanges ? FileGitState.Staged
                : file.HasWorkTreeChanges ? FileGitState.Modified
                : FileGitState.None;
            result[Normalize(file.Path)] = state;
            if (!string.IsNullOrWhiteSpace(file.OriginalPath)) result[Normalize(file.OriginalPath)] = state;
        }
        return result;
    }

    private static FileGitState Aggregate(IEnumerable<FileTreeNode> children)
    {
        var states = children.Select(c => c.GitState).Where(s => s != FileGitState.None).Distinct().ToArray();
        return states.Length switch { 0 => FileGitState.None, 1 => states[0], _ => FileGitState.Mixed };
    }

    private static FileAttributes GetAttributesSafe(string path)
    {
        try { return File.GetAttributes(path); }
        catch { return 0; }
    }

    private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('.', '/');
}
