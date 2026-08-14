namespace WinKero.Core.Git;

public sealed record GitBranchInfo
{
    public string? ObjectId { get; init; }
    public string? Head { get; init; }
    public string? Upstream { get; init; }
    public int Ahead { get; init; }
    public int Behind { get; init; }
    public bool IsDetached => string.Equals(Head, "(detached)", StringComparison.Ordinal);
    public bool IsPublished => !string.IsNullOrWhiteSpace(Upstream);
}

public sealed record GitFileStatus
{
    public required string Path { get; init; }
    public string? OriginalPath { get; init; }
    public string XY { get; init; } = "..";
    public bool IsUntracked { get; init; }
    public bool IsIgnored { get; init; }
    public bool IsConflict { get; init; }
    public bool IsRenamed { get; init; }
    public bool IsCopied { get; init; }
    public bool HasIndexChanges => !IsUntracked && !IsIgnored && XY.Length >= 1 && XY[0] != '.';
    public bool HasWorkTreeChanges => !IsIgnored && (IsUntracked || (XY.Length >= 2 && XY[1] != '.'));
}

public sealed record GitStatusSnapshot(GitBranchInfo Branch, IReadOnlyList<GitFileStatus> Files)
{
    public bool IsClean => Files.Count == 0;
    public int StagedCount => Files.Count(f => f.HasIndexChanges);
    public int UnstagedCount => Files.Count(f => f.HasWorkTreeChanges);
    public int ConflictCount => Files.Count(f => f.IsConflict);
}

public sealed record GitCommand(string FileName, IReadOnlyList<string> Arguments, string WorkingDirectory)
{
    // Optional stdin keeps path batching safe for filenames containing whitespace/newlines.
    public string? StandardInput { get; init; }
}
public sealed record GitCommandResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Success => ExitCode == 0;
    public void EnsureSuccess(string operation)
    {
        if (!Success) throw new GitCommandException(operation, ExitCode, StandardError, StandardOutput);
    }
}

public sealed class GitCommandException(string operation, int exitCode, string error, string output)
    : Exception($"Git {operation} failed with exit code {exitCode}: {FirstUsefulLine(error, output)}")
{
    public string Operation { get; } = operation;
    public int ExitCode { get; } = exitCode;
    public string Error { get; } = error;
    public string Output { get; } = output;

    private static string FirstUsefulLine(string error, string output)
        => (string.IsNullOrWhiteSpace(error) ? output : error)
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? "Unknown Git error";
}
