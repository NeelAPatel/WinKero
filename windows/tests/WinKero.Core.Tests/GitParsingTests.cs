using WinKero.Core.Git;

namespace WinKero.Core.Tests;

internal static class GitParsingTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("git.porcelain-parses-branch-ahead-behind", BranchHeader);
        yield return new("git.porcelain-parses-modified-staged-and-untracked", OrdinaryStates);
        yield return new("git.porcelain-parses-rename-with-spaces-and-unicode", RenameUnicode);
        yield return new("git.porcelain-parses-conflict", Conflict);
        yield return new("git.command-builder-uses-structured-arguments", CommandArguments);
        yield return new("git.branch-list-parser-handles-default-and-upstream", BranchList);
        yield return new("git.commit-parser-handles-nul-fields", CommitList);
        yield return new("git.numstat-parser-ignores-binary-counts", NumStat);
    }

    private static Task BranchHeader()
    {
        var raw = "# branch.oid abcdef\n# branch.head feature/x\n# branch.upstream origin/feature/x\n# branch.ab +2 -1\n";
        var status = GitPorcelainV2Parser.Parse(raw);
        AssertEx.Equal("feature/x", status.Branch.Head);
        AssertEx.Equal("origin/feature/x", status.Branch.Upstream);
        AssertEx.Equal(2, status.Branch.Ahead);
        AssertEx.Equal(1, status.Branch.Behind);
        return Task.CompletedTask;
    }

    private static Task OrdinaryStates()
    {
        var raw = "1 .M N... 100644 100644 100644 abc abc src/a.cs\0" +
                  "1 M. N... 100644 100644 100644 abc def src/b.cs\0" +
                  "? new file.txt\0" +
                  "! ignored.tmp\0";
        var status = GitPorcelainV2Parser.Parse(raw);
        AssertEx.Equal(4, status.Files.Count);
        AssertEx.True(status.Files.Single(f => f.Path == "src/a.cs").HasWorkTreeChanges);
        AssertEx.True(status.Files.Single(f => f.Path == "src/b.cs").HasIndexChanges);
        AssertEx.True(status.Files.Single(f => f.Path == "new file.txt").IsUntracked);
        AssertEx.True(status.Files.Single(f => f.Path == "ignored.tmp").IsIgnored);
        return Task.CompletedTask;
    }

    private static Task RenameUnicode()
    {
        var raw = "2 R. N... 100644 100644 100644 aaa bbb R100 src/renamed Ω.cs\0src/original file.cs\0";
        var status = GitPorcelainV2Parser.Parse(raw);
        var file = status.Files.Single();
        AssertEx.True(file.IsRenamed);
        AssertEx.Equal("src/renamed Ω.cs", file.Path);
        AssertEx.Equal("src/original file.cs", file.OriginalPath);
        return Task.CompletedTask;
    }

    private static Task Conflict()
    {
        var raw = "u UU N... 100644 100644 100644 100644 aaa bbb ccc src/conflict.cs\0";
        var file = GitPorcelainV2Parser.Parse(raw).Files.Single();
        AssertEx.True(file.IsConflict);
        AssertEx.Equal("UU", file.XY);
        return Task.CompletedTask;
    }

    private static Task BranchList()
    {
        var raw = "main\0*\0origin/main\0\nfeature/x\0 \0\0\n";
        var branches = GitOutputParser.ParseBranches(raw, "origin/HEAD -> origin/main");
        AssertEx.Equal(2, branches.Count);
        AssertEx.True(branches[0].IsCurrent);
        AssertEx.True(branches[0].IsDefault);
        return Task.CompletedTask;
    }

    private static Task CommitList()
    {
        var raw = "abcdef\0abc123\0Neel\02026-08-14T00:00:00Z\0Ship it\0HEAD -> main\0\n";
        var commits = GitOutputParser.ParseCommits(raw);
        AssertEx.Equal(1, commits.Count);
        AssertEx.Equal("Ship it", commits[0].Subject);
        AssertEx.Equal("Neel", commits[0].Author);
        return Task.CompletedTask;
    }

    private static Task NumStat()
    {
        var stats = GitOutputParser.ParseNumStat("12\t3\ta.cs\n-\t-\timage.png\n");
        AssertEx.Equal(12, stats.Added);
        AssertEx.Equal(3, stats.Deleted);
        return Task.CompletedTask;
    }

    private static Task CommandArguments()
    {
        var cmd = GitCommands.Status(@"C:\repo with spaces");
        AssertEx.Equal("git", cmd.FileName);
        AssertEx.True(cmd.Arguments.Contains("--porcelain=v2"));
        AssertEx.True(cmd.Arguments.Contains("-z"));
        AssertEx.Equal(@"C:\repo with spaces", cmd.WorkingDirectory);
        return Task.CompletedTask;
    }
}
