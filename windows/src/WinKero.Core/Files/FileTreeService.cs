using WinKero.Core.Git;

namespace WinKero.Core.Files;

public static class FileTreeService
{
    private static readonly EnumerationOptions ImmediateEnumeration = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,
        AttributesToSkip = 0
    };

    // Compatibility entry point: the snapshot is now intentionally shallow.
    public static async Task<FileTreeNode> BuildSnapshotAsync(
        string rootPath,
        GitStatusSnapshot? gitStatus,
        CancellationToken cancellationToken = default)
    {
        var root = ValidateRoot(rootPath);
        var index = CreateGitIndex(gitStatus);
        var children = await EnumerateDirectoryAsync(root, root, index, cancellationToken).ConfigureAwait(false);
        return new FileTreeNode
        {
            Name = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            FullPath = root,
            RelativePath = string.Empty,
            IsDirectory = true,
            GitState = index.GetState(string.Empty),
            Children = children
        };
    }

    public static Task<IReadOnlyList<FileTreeNode>> EnumerateDirectoryAsync(
        string rootPath,
        string directoryPath,
        FileTreeGitIndex? gitIndex = null,
        CancellationToken cancellationToken = default)
    {
        var root = ValidateRoot(rootPath);
        var directory = Path.GetFullPath(directoryPath);
        EnsureInsideRoot(root, directory);
        var index = gitIndex ?? FileTreeGitIndex.Empty;
        return Task.Run<IReadOnlyList<FileTreeNode>>(
            () => EnumerateDirectory(root, directory, index, cancellationToken),
            cancellationToken);
    }

    public static FileTreeGitIndex CreateGitIndex(GitStatusSnapshot? status)
    {
        if (status is null) return FileTreeGitIndex.Empty;

        var exact = new Dictionary<string, FileGitState>(StringComparer.OrdinalIgnoreCase);
        var ancestors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var untrackedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in status.Files)
        {
            var relative = NormalizeRelativePath(file.Path);
            if (relative.Length == 0) continue;

            var state = MapState(file);
            MergeExact(exact, relative, state);
            AddAncestors(ancestors, relative);

            // Porcelain's default untracked mode can collapse a whole untracked
            // directory to one `? path/` record. Descendants inherit that state lazily.
            if (file.IsUntracked && HasDirectorySuffix(file.Path))
                untrackedRoots.Add(relative);

            // Preserve source-side visibility for cross-directory renames without
            // forcing a disk scan. The old path is a virtual deleted entry.
            if (!string.IsNullOrWhiteSpace(file.OriginalPath))
            {
                var original = NormalizeRelativePath(file.OriginalPath);
                if (original.Length > 0 && !string.Equals(original, relative, StringComparison.OrdinalIgnoreCase))
                {
                    MergeExact(exact, original, FileGitState.Deleted);
                    AddAncestors(ancestors, original);
                }
            }
        }

        return new FileTreeGitIndex(exact, ancestors, untrackedRoots);
    }

    public static string NormalizeRelativePath(string path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        var normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal)) normalized = normalized[2..];
        normalized = normalized.Trim('/');
        return normalized == "." ? string.Empty : normalized;
    }

    internal static IEnumerable<string> EnumerateAncestors(string relativePath)
    {
        var normalized = NormalizeRelativePath(relativePath);
        if (normalized.Length == 0) yield break;

        var slash = normalized.LastIndexOf('/');
        while (slash >= 0)
        {
            var ancestor = normalized[..slash];
            if (ancestor.Length > 0) yield return ancestor;
            slash = ancestor.LastIndexOf('/');
        }
    }

    private static IReadOnlyList<FileTreeNode> EnumerateDirectory(
        string root,
        string directory,
        FileTreeGitIndex index,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var relativeDirectory = ToRelative(root, directory);
        var nodes = new Dictionary<string, FileTreeNode>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(directory))
        {
            try
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(directory, "*", ImmediateEnumeration))
                {
                    ct.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(entry);
                    if (string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase)) continue;

                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(entry); }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or FileNotFoundException or DirectoryNotFoundException)
                    {
                        continue;
                    }

                    var isDirectory = (attributes & FileAttributes.Directory) != 0;
                    var isReparse = (attributes & FileAttributes.ReparsePoint) != 0;
                    var relative = ToRelative(root, entry);
                    nodes[name] = new FileTreeNode
                    {
                        Name = name,
                        FullPath = entry,
                        RelativePath = relative,
                        IsDirectory = isDirectory,
                        IsReparsePoint = isReparse,
                        Exists = true,
                        GitState = index.GetState(relative)
                    };
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
            {
                // Inaccessible folders remain visible at their parent but simply expand empty.
            }
        }

        AddVirtualGitChildren(root, directory, relativeDirectory, index, nodes, ct);

        return nodes.Values
            .OrderByDescending(node => node.IsDirectory)
            .ThenBy(node => node.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private static void AddVirtualGitChildren(
        string root,
        string directory,
        string relativeDirectory,
        FileTreeGitIndex index,
        Dictionary<string, FileTreeNode> nodes,
        CancellationToken ct)
    {
        var prefix = relativeDirectory.Length == 0 ? string.Empty : relativeDirectory + "/";
        var virtualStates = new Dictionary<string, (bool IsDirectory, FileGitState State)>(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in index.ExactStates)
        {
            ct.ThrowIfCancellationRequested();
            var path = pair.Key;
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

            var remainder = path[prefix.Length..];
            if (remainder.Length == 0) continue;
            var slash = remainder.IndexOf('/');
            var childName = slash >= 0 ? remainder[..slash] : remainder;
            if (childName.Length == 0 || string.Equals(childName, ".git", StringComparison.OrdinalIgnoreCase)) continue;
            if (nodes.ContainsKey(childName)) continue;

            var isDirectory = slash >= 0;
            var state = isDirectory ? FileGitState.Mixed : pair.Value;
            if (virtualStates.TryGetValue(childName, out var existing))
                virtualStates[childName] = (existing.IsDirectory || isDirectory, MergeStates(existing.State, state));
            else
                virtualStates[childName] = (isDirectory, state);
        }

        foreach (var (name, info) in virtualStates)
        {
            var fullPath = Path.Combine(directory, name);
            var relative = relativeDirectory.Length == 0 ? name : relativeDirectory + "/" + name;
            nodes[name] = new FileTreeNode
            {
                Name = name,
                FullPath = fullPath,
                RelativePath = NormalizeRelativePath(relative),
                IsDirectory = info.IsDirectory,
                IsReparsePoint = false,
                Exists = File.Exists(fullPath) || Directory.Exists(fullPath),
                GitState = index.GetState(relative) is var indexed && indexed != FileGitState.None ? indexed : info.State
            };
        }
    }

    private static FileGitState MapState(GitFileStatus file)
    {
        if (file.IsConflict) return FileGitState.Conflict;
        if (file.IsIgnored) return FileGitState.Ignored;
        if (file.IsUntracked) return FileGitState.Untracked;
        if (file.XY.Contains('D')) return FileGitState.Deleted;
        if (file.IsRenamed) return FileGitState.Renamed;
        if (file.IsCopied || file.XY.Contains('A')) return FileGitState.Added;
        if (file.HasIndexChanges || file.HasWorkTreeChanges) return FileGitState.Modified;
        return FileGitState.None;
    }

    private static void MergeExact(Dictionary<string, FileGitState> states, string path, FileGitState state)
    {
        if (states.TryGetValue(path, out var existing)) states[path] = MergeStates(existing, state);
        else states[path] = state;
    }

    private static FileGitState MergeStates(FileGitState a, FileGitState b)
    {
        if (a == FileGitState.None) return b;
        if (b == FileGitState.None || a == b) return a;
        if (a == FileGitState.Conflict || b == FileGitState.Conflict) return FileGitState.Conflict;
        return FileGitState.Mixed;
    }

    private static void AddAncestors(HashSet<string> ancestors, string path)
    {
        foreach (var ancestor in EnumerateAncestors(path)) ancestors.Add(ancestor);
        ancestors.Add(string.Empty);
    }

    private static bool HasDirectorySuffix(string path) =>
        path.EndsWith('/', StringComparison.Ordinal) || path.EndsWith('\\');

    private static string ValidateRoot(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath)) throw new ArgumentException("Project root is required.", nameof(rootPath));
        return Path.GetFullPath(rootPath);
    }

    private static void EnsureInsideRoot(string root, string path)
    {
        var rootWithSeparator = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!string.Equals(root, path, StringComparison.OrdinalIgnoreCase) &&
            !path.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Directory escapes the project root.");
    }

    private static string ToRelative(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative == "." ? string.Empty : NormalizeRelativePath(relative);
    }
}
