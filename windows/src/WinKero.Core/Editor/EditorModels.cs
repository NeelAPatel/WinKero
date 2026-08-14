namespace WinKero.Core.Editor;

public enum ExternalChangeState { None, Conflict, Missing }

public sealed record EditorBuffer
{
    public required string Path { get; init; }
    public required string Text { get; init; }
    public required string LastKnownDiskHash { get; init; }
    public DateTimeOffset LastKnownWriteUtc { get; init; }
    public bool IsDirty { get; init; }
    public ExternalChangeState ExternalChange { get; init; }
    public string? ExternalText { get; init; }
}

public sealed class FileTooLargeException(string path, long size, long limit)
    : IOException($"File '{path}' is {size:N0} bytes; WinKero's lightweight editor limit is {limit:N0} bytes.");

public sealed class ExternalFileConflictException(string path)
    : IOException($"'{path}' changed on disk while the WinKero buffer has unsaved changes.");

public sealed record TextMatch(int Index, int Length);
public sealed record ReplaceResult(string Text, int Replacements);
