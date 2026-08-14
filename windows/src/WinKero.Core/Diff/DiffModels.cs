using WinKero.Core.Models;

namespace WinKero.Core.Diff;

public enum DiffLineKind { Context, Added, Removed, NoNewlineMarker }

public sealed record DiffLine(DiffLineKind Kind, string Text, int? OldLineNumber, int? NewLineNumber);
public sealed record DiffHunk(int OldStart, int OldCount, int NewStart, int NewCount, string Header, IReadOnlyList<DiffLine> Lines);
public sealed record DiffFile
{
    public string? OldPath { get; init; }
    public string? NewPath { get; init; }
    public bool IsRename { get; init; }
    public bool IsBinary { get; init; }
    public bool IsNewFile { get; init; }
    public bool IsDeletedFile { get; init; }
    public IReadOnlyList<DiffHunk> Hunks { get; init; } = [];
}
public sealed record DiffDocument(IReadOnlyList<DiffFile> Files);

public static class DiffEligibility
{
    public static bool CanEdit(DiffSourceKind source, bool isBinary) => source == DiffSourceKind.WorkingTree && !isBinary;
}
