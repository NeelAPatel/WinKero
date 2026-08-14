namespace WinKero.Core.Git;

public enum GitPrimaryCommitAction
{
    None,
    CommitStaged,
    StageAllAndCommit
}

public static class GitCommitPolicy
{
    public static GitPrimaryCommitAction SelectPrimaryAction(GitStatusSnapshot? status)
    {
        if (status is null || status.ConflictCount > 0) return GitPrimaryCommitAction.None;
        if (status.StagedCount > 0) return GitPrimaryCommitAction.CommitStaged;
        if (status.UnstagedCount > 0) return GitPrimaryCommitAction.StageAllAndCommit;
        return GitPrimaryCommitAction.None;
    }
}
