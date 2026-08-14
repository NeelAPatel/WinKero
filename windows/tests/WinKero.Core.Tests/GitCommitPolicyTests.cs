using WinKero.Core.Git;

namespace WinKero.Core.Tests;

internal static class GitCommitPolicyTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("git.commit-policy-disables-conflicts", ConflictsDisablePrimary);
        yield return new("git.commit-policy-prefers-staged-scope", StagedIsPrimary);
        yield return new("git.commit-policy-stages-all-when-only-unstaged", UnstagedUsesStageAll);
        yield return new("git.commit-policy-disables-clean-tree", CleanDisablesPrimary);
    }

    private static Task ConflictsDisablePrimary()
    {
        var status = Snapshot(new GitFileStatus { Path = "conflict.cs", XY = "UU", IsConflict = true });
        AssertEx.Equal(GitPrimaryCommitAction.None, GitCommitPolicy.SelectPrimaryAction(status));
        return Task.CompletedTask;
    }

    private static Task StagedIsPrimary()
    {
        var status = Snapshot(
            new GitFileStatus { Path = "staged.cs", XY = "M." },
            new GitFileStatus { Path = "unstaged.cs", XY = ".M" });
        AssertEx.Equal(GitPrimaryCommitAction.CommitStaged, GitCommitPolicy.SelectPrimaryAction(status));
        return Task.CompletedTask;
    }

    private static Task UnstagedUsesStageAll()
    {
        var status = Snapshot(
            new GitFileStatus { Path = "unstaged.cs", XY = ".M" },
            new GitFileStatus { Path = "new.cs", XY = "??", IsUntracked = true });
        AssertEx.Equal(GitPrimaryCommitAction.StageAllAndCommit, GitCommitPolicy.SelectPrimaryAction(status));
        return Task.CompletedTask;
    }

    private static Task CleanDisablesPrimary()
    {
        AssertEx.Equal(GitPrimaryCommitAction.None, GitCommitPolicy.SelectPrimaryAction(Snapshot()));
        return Task.CompletedTask;
    }

    private static GitStatusSnapshot Snapshot(params GitFileStatus[] files) => new(new GitBranchInfo { Head = "main" }, files);
}
