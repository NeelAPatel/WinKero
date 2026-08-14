namespace WinKero.Core.Files;

public enum FileGitState { None, Modified, Staged, Untracked, Ignored, Conflict, Mixed }

public sealed record FileTreeNode
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required string RelativePath { get; init; }
    public bool IsDirectory { get; init; }
    public bool IsReparsePoint { get; init; }
    public FileGitState GitState { get; init; }
    public IReadOnlyList<FileTreeNode> Children { get; init; } = [];
}
