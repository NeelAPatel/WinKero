namespace WinKero.Core.Files;

public enum FileGitState
{
    None,
    Modified,
    Added,
    Deleted,
    Renamed,
    Untracked,
    Ignored,
    Conflict,
    Mixed
}

public sealed record FileTreeNode
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required string RelativePath { get; init; }
    public bool IsDirectory { get; init; }
    public bool IsReparsePoint { get; init; }
    public bool Exists { get; init; } = true;
    public FileGitState GitState { get; init; }

    // Kept for source compatibility. Lazy tree enumeration never pre-populates this.
    public IReadOnlyList<FileTreeNode> Children { get; init; } = [];
}

public sealed class FileTreeGitIndex
{
    private readonly Dictionary<string, FileGitState> _exactStates;
    private readonly HashSet<string> _changedAncestors;
    private readonly HashSet<string> _inheritedUntrackedRoots;

    internal FileTreeGitIndex(
        Dictionary<string, FileGitState> exactStates,
        HashSet<string> changedAncestors,
        HashSet<string> inheritedUntrackedRoots)
    {
        _exactStates = exactStates;
        _changedAncestors = changedAncestors;
        _inheritedUntrackedRoots = inheritedUntrackedRoots;
    }

    public static FileTreeGitIndex Empty { get; } = new(
        new Dictionary<string, FileGitState>(StringComparer.OrdinalIgnoreCase),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    public FileGitState GetState(string relativePath)
    {
        var normalized = FileTreeService.NormalizeRelativePath(relativePath);
        if (_exactStates.TryGetValue(normalized, out var exact)) return exact;

        foreach (var ancestor in FileTreeService.EnumerateAncestors(normalized))
        {
            if (_exactStates.TryGetValue(ancestor, out var ancestorState) && ancestorState == FileGitState.Ignored)
                return FileGitState.Ignored;
            if (_inheritedUntrackedRoots.Contains(ancestor))
                return FileGitState.Untracked;
        }

        return _changedAncestors.Contains(normalized) ? FileGitState.Mixed : FileGitState.None;
    }

    public bool HasDescendants(string relativeDirectory) =>
        _changedAncestors.Contains(FileTreeService.NormalizeRelativePath(relativeDirectory));

    internal IEnumerable<KeyValuePair<string, FileGitState>> ExactStates => _exactStates;
}
