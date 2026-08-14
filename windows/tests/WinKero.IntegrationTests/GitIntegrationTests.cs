using System.Diagnostics;
using WinKero.Core.Git;

namespace WinKero.IntegrationTests;

internal static class GitIntegrationTests
{
    public static void Register()
    {
        TestHarness.Add("git.local-remote-complete-workflow", CompleteLocalRemoteWorkflowAsync);
        TestHarness.Add("git.conflict-status-and-resolution", ConflictStatusAsync);
    }

    private static async Task CompleteLocalRemoteWorkflowAsync()
    {
        using var fixture = new GitFixture();
        var repo = fixture.CreateDirectory("work");
        var remote = fixture.CreateDirectory("remote.git");
        await RawAsync(fixture.Root, "init", "--bare", remote);
        await RawAsync(repo, "init", "--initial-branch=main");
        await ConfigureIdentityAsync(repo);
        var service = new GitService(new ProcessGitCommandRunner());

        await File.WriteAllTextAsync(Path.Combine(repo, "hello.txt"), "one\n");
        var status = await service.GetStatusAsync(repo);
        AssertEx.True(status.Files.Any(x => x.Path == "hello.txt" && x.IsUntracked));
        await service.StageAsync(repo, ["hello.txt"]);
        AssertEx.True((await service.GetStatusAsync(repo)).StagedCount == 1);
        await service.CommitAsync(repo, "initial");
        AssertEx.True((await service.GetStatusAsync(repo)).IsClean);

        await RawAsync(repo, "remote", "add", "origin", remote);
        await service.PublishAsync(repo, "origin", "main");
        await RawAsync(remote, "symbolic-ref", "HEAD", "refs/heads/main");
        AssertEx.True((await service.GetStatusAsync(repo)).Branch.IsPublished);

        await service.CreateBranchAsync(repo, "feature/local-test");
        await File.AppendAllTextAsync(Path.Combine(repo, "hello.txt"), "two\n");
        var diff = await service.GetDiffAsync(repo, false, "hello.txt");
        AssertEx.Contains("+two", diff);
        await service.StageAllAndCommitAsync(repo, "feature change");
        await service.PublishAsync(repo, "origin", "feature/local-test");
        AssertEx.True((await service.GetBranchesAsync(repo)).Any(x => x.Name == "feature/local-test" && x.IsCurrent));
        AssertEx.True((await service.GetRecentCommitsAsync(repo, 10)).Count >= 2);

        await File.WriteAllTextAsync(Path.Combine(repo, "untracked.tmp"), "scratch");
        await service.StashAllAsync(repo);
        AssertEx.False(File.Exists(Path.Combine(repo, "untracked.tmp")));
        await service.PopStashAsync(repo);
        AssertEx.True(File.Exists(Path.Combine(repo, "untracked.tmp")));
        File.Delete(Path.Combine(repo, "untracked.tmp"));

        await service.SwitchBranchAsync(repo, "main");
        var clone = fixture.CreateDirectory("peer");
        await RawAsync(fixture.Root, "clone", remote, clone);
        await ConfigureIdentityAsync(clone);
        await File.AppendAllTextAsync(Path.Combine(clone, "hello.txt"), "peer\n");
        await RawAsync(clone, "add", "hello.txt");
        await RawAsync(clone, "commit", "-m", "peer change");
        await RawAsync(clone, "push", "origin", "main");

        await service.FetchAsync(repo);
        var beforePull = await service.GetStatusAsync(repo);
        AssertEx.True(beforePull.Branch.Behind >= 1, "Expected local main to be behind origin/main after peer push.");
        await service.PullFastForwardOnlyAsync(repo);
        AssertEx.True((await File.ReadAllTextAsync(Path.Combine(repo, "hello.txt"))).Contains("peer", StringComparison.Ordinal));

        await File.AppendAllTextAsync(Path.Combine(repo, "hello.txt"), "local push\n");
        await service.StageAllAndCommitAsync(repo, "local push");
        await service.PushAsync(repo);
        await service.SyncAsync(repo);
        var final = await service.GetStatusAsync(repo);
        AssertEx.Equal(0, final.Branch.Ahead);
        AssertEx.Equal(0, final.Branch.Behind);
    }

    private static async Task ConflictStatusAsync()
    {
        using var fixture = new GitFixture();
        var repo = fixture.CreateDirectory("conflict");
        await RawAsync(repo, "init", "--initial-branch=main");
        await ConfigureIdentityAsync(repo);
        var service = new GitService(new ProcessGitCommandRunner());
        var path = Path.Combine(repo, "shared.txt");
        await File.WriteAllTextAsync(path, "base\n");
        await RawAsync(repo, "add", "shared.txt");
        await RawAsync(repo, "commit", "-m", "base");

        await service.CreateBranchAsync(repo, "feature");
        await File.WriteAllTextAsync(path, "feature\n");
        await service.StageAllAndCommitAsync(repo, "feature");
        await service.SwitchBranchAsync(repo, "main");
        await File.WriteAllTextAsync(path, "main\n");
        await service.StageAllAndCommitAsync(repo, "main");
        var merge = await RawAsync(repo, allowFailure: true, "merge", "feature");
        AssertEx.True(merge != 0, "Fixture merge should conflict.");
        var conflicted = await service.GetStatusAsync(repo);
        AssertEx.True(conflicted.Files.Any(x => x.Path == "shared.txt" && x.IsConflict));

        await File.WriteAllTextAsync(path, "resolved\n");
        await service.StageAsync(repo, ["shared.txt"]);
        var resolved = await service.GetStatusAsync(repo);
        AssertEx.False(resolved.Files.Any(x => x.IsConflict));
        await RawAsync(repo, true, "merge", "--abort");
    }

    private static Task ConfigureIdentityAsync(string repo) => ConfigureIdentityCoreAsync(repo);
    private static async Task ConfigureIdentityCoreAsync(string repo)
    {
        await RawAsync(repo, "config", "user.name", "WinKero Tests");
        await RawAsync(repo, "config", "user.email", "winkero-tests@example.invalid");
    }

    private static async Task<int> RawAsync(string cwd, params string[] args) => await RawAsync(cwd, false, args);
    private static async Task<int> RawAsync(string cwd, bool allowFailure, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = cwd, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("git could not start.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await stdout; var error = await stderr;
        if (!allowFailure && process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)} failed ({process.ExitCode}): {error}\n{output}");
        return process.ExitCode;
    }

    private sealed class GitFixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "WinKero-GitTests-" + Guid.NewGuid().ToString("N"));
        public GitFixture() => Directory.CreateDirectory(Root);
        public string CreateDirectory(string name) { var path = Path.Combine(Root, name); Directory.CreateDirectory(path); return path; }
        public void Dispose() { try { Directory.Delete(Root, true); } catch { } }
    }
}
