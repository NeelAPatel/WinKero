namespace WinKero.Core.Git;

public sealed class GitService(IGitCommandRunner runner)
{
    private readonly IGitCommandRunner _runner = runner ?? throw new ArgumentNullException(nameof(runner));

    public async Task<GitStatusSnapshot> GetStatusAsync(string repo, CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(GitCommands.Status(repo), ct).ConfigureAwait(false);
        result.EnsureSuccess("status");
        return GitPorcelainV2Parser.Parse(result.StandardOutput);
    }

    public Task StageAsync(string repo, IEnumerable<string> paths, CancellationToken ct = default) => RunOk(GitCommands.Stage(repo, paths), "stage", ct);
    public Task UnstageAsync(string repo, IEnumerable<string> paths, CancellationToken ct = default) => RunOk(GitCommands.Unstage(repo, paths), "unstage", ct);
    public Task DiscardAllTrackedAsync(string repo, CancellationToken ct = default) => RunOk(GitCommands.DiscardAllTracked(repo), "discard all tracked changes", ct);
    public Task DiscardAsync(string repo, IEnumerable<string> paths, CancellationToken ct = default) => RunOk(GitCommands.Discard(repo, paths), "discard", ct);
    public async Task<IReadOnlyList<string>> GetRemotesAsync(string repo, CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(GitCommands.Remotes(repo), ct).ConfigureAwait(false);
        result.EnsureSuccess("list remotes");
        return result.StandardOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public Task FetchAsync(string repo, CancellationToken ct = default) => RunOk(GitCommands.Fetch(repo), "fetch", ct);
    public Task PullFastForwardOnlyAsync(string repo, CancellationToken ct = default) => RunOk(GitCommands.PullFastForwardOnly(repo), "pull --ff-only", ct);
    public Task PushAsync(string repo, CancellationToken ct = default) => RunOk(GitCommands.Push(repo), "push", ct);
    public Task PublishAsync(string repo, string remote, string branch, CancellationToken ct = default) => RunOk(GitCommands.PublishBranch(repo, remote, branch), "publish branch", ct);
    public Task StashAllAsync(string repo, CancellationToken ct = default) => RunOk(GitCommands.StashAll(repo), "stash", ct);
    public Task PopStashAsync(string repo, CancellationToken ct = default) => RunOk(GitCommands.PopStash(repo), "stash pop", ct);
    public Task SwitchBranchAsync(string repo, string branch, CancellationToken ct = default) => RunOk(GitCommands.SwitchBranch(repo, branch), "switch branch", ct);
    public Task CreateBranchAsync(string repo, string branch, CancellationToken ct = default) => RunOk(GitCommands.CreateBranch(repo, branch), "create branch", ct);
    public Task InitAsync(string directory, CancellationToken ct = default) => RunOk(GitCommands.Init(directory), "init", ct);

    public async Task CommitAsync(string repo, string message, bool stageAllTracked = false, bool amend = false, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(message) && !amend) throw new ArgumentException("Commit message is required.", nameof(message));
        if (stageAllTracked) await RunOk(GitCommands.StageAllTracked(repo), "stage all tracked", ct).ConfigureAwait(false);
        await RunOk(GitCommands.Commit(repo, message, amend), amend ? "amend" : "commit", ct).ConfigureAwait(false);
    }

    public async Task StageAllAndCommitAsync(string repo, string message, bool amend = false, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(message) && !amend) throw new ArgumentException("Commit message is required.", nameof(message));
        await RunOk(GitCommands.StageAllIncludingUntracked(repo), "stage all", ct).ConfigureAwait(false);
        if (amend && string.IsNullOrWhiteSpace(message)) await RunOk(GitCommands.CommitAmendNoEdit(repo), "amend", ct).ConfigureAwait(false);
        else await RunOk(GitCommands.Commit(repo, message, amend), amend ? "amend" : "commit", ct).ConfigureAwait(false);
    }

    public Task AmendNoEditAsync(string repo, CancellationToken ct = default) => RunOk(GitCommands.CommitAmendNoEdit(repo), "amend", ct);

    public async Task SyncAsync(string repo, CancellationToken ct = default)
    {
        await PullFastForwardOnlyAsync(repo, ct).ConfigureAwait(false);
        await PushAsync(repo, ct).ConfigureAwait(false);
    }

    public async Task<string> GetDiffAsync(string repo, bool staged, string? path = null, CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(staged ? GitCommands.DiffStaged(repo, path) : GitCommands.DiffWorking(repo, path), ct).ConfigureAwait(false);
        result.EnsureSuccess(staged ? "staged diff" : "working diff");
        return result.StandardOutput;
    }

    public async Task<string> GetCommitDiffAsync(string repo, string commit, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(commit)) throw new ArgumentException("Commit is required.", nameof(commit));
        var result = await _runner.RunAsync(GitCommands.DiffCommit(repo, commit), ct).ConfigureAwait(false);
        result.EnsureSuccess("commit diff");
        return result.StandardOutput;
    }


    public async Task<IReadOnlyList<GitLocalBranch>> GetBranchesAsync(string repo, CancellationToken ct = default)
    {
        var branches = await _runner.RunAsync(GitCommands.BranchList(repo), ct).ConfigureAwait(false);
        branches.EnsureSuccess("list branches");
        var head = await _runner.RunAsync(GitCommands.DefaultRemoteHead(repo), ct).ConfigureAwait(false);
        return GitOutputParser.ParseBranches(branches.StandardOutput, head.Success ? head.StandardOutput : null);
    }

    public async Task<IReadOnlyList<GitCommitInfo>> GetRecentCommitsAsync(string repo, int count = 50, CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(GitCommands.RecentCommits(repo, count), ct).ConfigureAwait(false);
        result.EnsureSuccess("recent commits");
        return GitOutputParser.ParseCommits(result.StandardOutput);
    }

    public async Task<GitLineStats> GetLineStatsAsync(string repo, CancellationToken ct = default)
    {
        var work = await _runner.RunAsync(GitCommands.NumStatWorking(repo), ct).ConfigureAwait(false);
        var staged = await _runner.RunAsync(GitCommands.NumStatStaged(repo), ct).ConfigureAwait(false);
        if (!work.Success && !staged.Success) work.EnsureSuccess("line statistics");
        var a = work.Success ? GitOutputParser.ParseNumStat(work.StandardOutput) : new GitLineStats(0, 0);
        var b = staged.Success ? GitOutputParser.ParseNumStat(staged.StandardOutput) : new GitLineStats(0, 0);
        return new GitLineStats(a.Added + b.Added, a.Deleted + b.Deleted);
    }


    public async Task<IReadOnlyList<string>> GetProjectFilesAsync(string repo, CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(GitCommands.ListTrackedAndUntracked(repo), ct).ConfigureAwait(false);
        result.EnsureSuccess("list project files");
        return result.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<IReadOnlySet<string>> GetIgnoredPathsAsync(string repo, IEnumerable<string> relativePaths, CancellationToken ct = default)
    {
        var normalized = relativePaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path.Replace('\\', '/').TrimStart('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (normalized.Length == 0) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in normalized.Chunk(128))
        {
            ct.ThrowIfCancellationRequested();
            var result = await _runner.RunAsync(GitCommands.CheckIgnored(repo, chunk), ct).ConfigureAwait(false);
            if (result.ExitCode is not 0 and not 1) result.EnsureSuccess("check ignored files");
            if (result.ExitCode != 0) continue;
            foreach (var path in result.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                ignored.Add(path.Replace('\\', '/').TrimStart('/'));
        }
        return ignored;
    }

    private async Task RunOk(GitCommand command, string operation, CancellationToken ct)
    {
        var result = await _runner.RunAsync(command, ct).ConfigureAwait(false);
        result.EnsureSuccess(operation);
    }
}
