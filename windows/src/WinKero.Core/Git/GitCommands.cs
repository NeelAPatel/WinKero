namespace WinKero.Core.Git;

public static class GitCommands
{
    public static GitCommand Status(string cwd) => Cmd(cwd, "status", "--porcelain=v2", "-z", "--branch", "--untracked-files=normal");
    public static GitCommand Stage(string cwd, IEnumerable<string> paths) => Cmd(cwd, ["add", "--", .. paths]);
    public static GitCommand Unstage(string cwd, IEnumerable<string> paths) => Cmd(cwd, ["restore", "--staged", "--", .. paths]);
    public static GitCommand Discard(string cwd, IEnumerable<string> paths) => Cmd(cwd, ["restore", "--worktree", "--", .. paths]);
    public static GitCommand StageAllTracked(string cwd) => Cmd(cwd, "add", "-u");
    public static GitCommand StageAllIncludingUntracked(string cwd) => Cmd(cwd, "add", "-A");
    public static GitCommand DiscardAllTracked(string cwd) => Cmd(cwd, "restore", "--staged", "--worktree", ".");
    public static GitCommand Commit(string cwd, string message, bool amend = false)
        => amend ? Cmd(cwd, "commit", "--amend", "-m", message) : Cmd(cwd, "commit", "-m", message);
    public static GitCommand CommitAmendNoEdit(string cwd) => Cmd(cwd, "commit", "--amend", "--no-edit");
    public static GitCommand BranchList(string cwd) => Cmd(cwd, "for-each-ref", "--format=%(refname:short)%00%(HEAD)%00%(upstream:short)%00", "refs/heads/");
    public static GitCommand DefaultRemoteHead(string cwd) => Cmd(cwd, "symbolic-ref", "--quiet", "refs/remotes/origin/HEAD");
    public static GitCommand SwitchBranch(string cwd, string branch) => Cmd(cwd, "switch", branch);
    public static GitCommand CreateBranch(string cwd, string branch) => Cmd(cwd, "switch", "-c", branch);
    public static GitCommand Remotes(string cwd) => Cmd(cwd, "remote");
    public static GitCommand Fetch(string cwd) => Cmd(cwd, "fetch", "--prune");
    public static GitCommand PullFastForwardOnly(string cwd) => Cmd(cwd, "pull", "--ff-only");
    public static GitCommand Push(string cwd) => Cmd(cwd, "push");
    public static GitCommand PublishBranch(string cwd, string remote, string branch) => Cmd(cwd, "push", "-u", remote, branch);
    public static GitCommand StashAll(string cwd) => Cmd(cwd, "stash", "push", "--include-untracked");
    public static GitCommand PopStash(string cwd) => Cmd(cwd, "stash", "pop");
    public static GitCommand Init(string cwd) => Cmd(cwd, "init");
    public static GitCommand NumStatWorking(string cwd) => Cmd(cwd, "diff", "--numstat", "--no-ext-diff");
    public static GitCommand NumStatStaged(string cwd) => Cmd(cwd, "diff", "--cached", "--numstat", "--no-ext-diff");
    public static GitCommand RecentCommits(string cwd, int count = 50) => Cmd(cwd, "log", $"--max-count={Math.Clamp(count, 1, 500)}", "--date=iso-strict", "--pretty=format:%H%x00%h%x00%an%x00%aI%x00%s%x00%D%x00");
    public static GitCommand DiffWorking(string cwd, string? path = null) => path is null ? Cmd(cwd, "diff", "--no-ext-diff", "--binary") : Cmd(cwd, "diff", "--no-ext-diff", "--binary", "--", path);
    public static GitCommand DiffStaged(string cwd, string? path = null) => path is null ? Cmd(cwd, "diff", "--cached", "--no-ext-diff", "--binary") : Cmd(cwd, "diff", "--cached", "--no-ext-diff", "--binary", "--", path);
    public static GitCommand DiffCommit(string cwd, string commit) => Cmd(cwd, "show", "--no-ext-diff", "--format=", "--binary", commit);
    public static GitCommand ListTrackedAndUntracked(string cwd) => Cmd(cwd, "ls-files", "-z", "--cached", "--others", "--exclude-standard");
    public static GitCommand CheckIgnored(string cwd, IReadOnlyList<string> paths)
        => Cmd(cwd, "check-ignore", "-z", "--stdin") with
        {
            StandardInput = string.Join("\0", paths) + "\0"
        };

    public static GitCommand Cmd(string cwd, params string[] args) => new("git", args, cwd);
    public static GitCommand Cmd(string cwd, IReadOnlyList<string> args) => new("git", args, cwd);
}
