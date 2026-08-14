using WinKero.Core.Files;
using WinKero.Core.Git;

namespace WinKero.Core.Tests;

internal static class FileTreeServiceTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return TestCase.Sync("File tree normalization preserves leading dot names", NormalizePreservesLeadingDots);
        yield return new TestCase("File tree root enumeration is shallow", RootEnumerationIsShallow);
        yield return new TestCase("File tree synthesizes deleted Git files", SynthesizesDeletedFiles);
        yield return new TestCase("File tree synthesizes deleted Git directory chain lazily", SynthesizesDeletedDirectoryChain);
        yield return new TestCase("File tree marks changed parent without reading descendants", MarksChangedParent);
        yield return TestCase.Sync("File tree maps Git add modify delete and rename states", MapsGitStates);
        yield return new TestCase("File tree propagates collapsed untracked-directory state lazily", PropagatesUntrackedDirectoryState);
        yield return new TestCase("File tree rejects directory escapes", RejectsDirectoryEscapes);
        yield return TestCase.Sync("Git status avoids global ignored enumeration", StatusAvoidsIgnoredEnumeration);
        yield return TestCase.Sync("Git ignored-path query is explicit and NUL-delimited", CheckIgnoredCommandIsExplicit);
        yield return new TestCase("Git ignored-path service parses batched NUL output", ParsesIgnoredPaths);
    }

    private static void NormalizePreservesLeadingDots()
    {
        AssertEx.Equal(".env", FileTreeService.NormalizeRelativePath(".env"));
        AssertEx.Equal(".config/settings.json", FileTreeService.NormalizeRelativePath("./.config/settings.json"));
        AssertEx.Equal("nested/.gitkeep", FileTreeService.NormalizeRelativePath(@"nested\.gitkeep"));
    }

    private static async Task RootEnumerationIsShallow()
    {
        using var temp = TempTree.Create();
        var nested = Directory.CreateDirectory(Path.Combine(temp.Root, "nested"));
        await File.WriteAllTextAsync(Path.Combine(nested.FullName, "child.txt"), "child");
        await File.WriteAllTextAsync(Path.Combine(temp.Root, "root.txt"), "root");

        var rootItems = await FileTreeService.EnumerateDirectoryAsync(temp.Root, temp.Root);
        var nestedNode = rootItems.Single(item => item.Name == "nested");
        AssertEx.True(nestedNode.IsDirectory);
        AssertEx.Equal(0, nestedNode.Children.Count, "Collapsed descendants must not be materialized.");

        var nestedItems = await FileTreeService.EnumerateDirectoryAsync(temp.Root, nested.FullName);
        AssertEx.Equal(1, nestedItems.Count);
        AssertEx.Equal("child.txt", nestedItems[0].Name);
    }

    private static async Task SynthesizesDeletedFiles()
    {
        using var temp = TempTree.Create();
        var index = FileTreeService.CreateGitIndex(Status(new GitFileStatus
        {
            Path = "gone.txt",
            XY = ".D"
        }));

        var items = await FileTreeService.EnumerateDirectoryAsync(temp.Root, temp.Root, index);
        var gone = items.Single(item => item.Name == "gone.txt");
        AssertEx.False(gone.Exists);
        AssertEx.False(gone.IsDirectory);
        AssertEx.Equal(FileGitState.Deleted, gone.GitState);
    }

    private static async Task SynthesizesDeletedDirectoryChain()
    {
        using var temp = TempTree.Create();
        var index = FileTreeService.CreateGitIndex(Status(new GitFileStatus
        {
            Path = "old/sub/file.txt",
            XY = ".D"
        }));

        var rootItems = await FileTreeService.EnumerateDirectoryAsync(temp.Root, temp.Root, index);
        var old = rootItems.Single(item => item.Name == "old");
        AssertEx.True(old.IsDirectory);
        AssertEx.False(old.Exists);
        AssertEx.Equal(FileGitState.Mixed, old.GitState);

        var oldItems = await FileTreeService.EnumerateDirectoryAsync(temp.Root, old.FullPath, index);
        var sub = oldItems.Single(item => item.Name == "sub");
        AssertEx.True(sub.IsDirectory);
        AssertEx.False(sub.Exists);

        var subItems = await FileTreeService.EnumerateDirectoryAsync(temp.Root, sub.FullPath, index);
        var file = subItems.Single(item => item.Name == "file.txt");
        AssertEx.Equal(FileGitState.Deleted, file.GitState);
        AssertEx.False(file.Exists);
    }

    private static async Task MarksChangedParent()
    {
        using var temp = TempTree.Create();
        Directory.CreateDirectory(Path.Combine(temp.Root, "src"));
        var index = FileTreeService.CreateGitIndex(Status(new GitFileStatus
        {
            Path = "src/main.cs",
            XY = ".M"
        }));

        var items = await FileTreeService.EnumerateDirectoryAsync(temp.Root, temp.Root, index);
        var src = items.Single(item => item.Name == "src");
        AssertEx.Equal(FileGitState.Mixed, src.GitState);
        AssertEx.Equal(0, src.Children.Count);
    }

    private static void MapsGitStates()
    {
        var index = FileTreeService.CreateGitIndex(Status(
            new GitFileStatus { Path = "added.txt", XY = "A." },
            new GitFileStatus { Path = "modified.txt", XY = ".M" },
            new GitFileStatus { Path = "deleted.txt", XY = ".D" },
            new GitFileStatus
            {
                Path = "renamed.txt",
                OriginalPath = "old-name.txt",
                XY = "R.",
                IsRenamed = true
            }));

        AssertEx.Equal(FileGitState.Added, index.GetState("added.txt"));
        AssertEx.Equal(FileGitState.Modified, index.GetState("modified.txt"));
        AssertEx.Equal(FileGitState.Deleted, index.GetState("deleted.txt"));
        AssertEx.Equal(FileGitState.Renamed, index.GetState("renamed.txt"));
        AssertEx.Equal(FileGitState.Deleted, index.GetState("old-name.txt"));
    }

    private static async Task PropagatesUntrackedDirectoryState()
    {
        using var temp = TempTree.Create();
        var scratch = Directory.CreateDirectory(Path.Combine(temp.Root, "scratch"));
        await File.WriteAllTextAsync(Path.Combine(scratch.FullName, "note.txt"), "new");
        var index = FileTreeService.CreateGitIndex(Status(new GitFileStatus
        {
            Path = "scratch/",
            XY = "??",
            IsUntracked = true
        }));

        var rootItems = await FileTreeService.EnumerateDirectoryAsync(temp.Root, temp.Root, index);
        AssertEx.Equal(FileGitState.Untracked, rootItems.Single(item => item.Name == "scratch").GitState);

        var children = await FileTreeService.EnumerateDirectoryAsync(temp.Root, scratch.FullName, index);
        AssertEx.Equal(FileGitState.Untracked, children.Single(item => item.Name == "note.txt").GitState);
    }

    private static async Task RejectsDirectoryEscapes()
    {
        using var temp = TempTree.Create();
        var outside = Path.Combine(Path.GetDirectoryName(temp.Root)!, "outside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            await AssertEx.ThrowsAsync<InvalidOperationException>(() =>
                FileTreeService.EnumerateDirectoryAsync(temp.Root, outside));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    private static void StatusAvoidsIgnoredEnumeration()
    {
        var command = GitCommands.Status("repo");
        AssertEx.False(command.Arguments.Any(arg => arg.StartsWith("--ignored", StringComparison.Ordinal)));
        AssertEx.True(command.Arguments.Contains("--porcelain=v2"));
        AssertEx.True(command.Arguments.Contains("-z"));
        AssertEx.True(command.Arguments.Contains("--untracked-files=normal"));
    }

    private static void CheckIgnoredCommandIsExplicit()
    {
        var command = GitCommands.CheckIgnored("repo", [".venv", "src/generated"]);
        AssertEx.Equal("check-ignore", command.Arguments[0]);
        AssertEx.True(command.Arguments.Contains("-z"));
        AssertEx.True(command.Arguments.Contains("--stdin"));
        AssertEx.Equal(".venv\0src/generated\0", command.StandardInput);
    }


    private static async Task ParsesIgnoredPaths()
    {
        var runner = new RecordingRunner(new GitCommandResult(0, ".venv\0src/generated\0", string.Empty));
        var service = new GitService(runner);
        var ignored = await service.GetIgnoredPathsAsync("repo", [".venv", "src/generated", "src/normal"]);

        AssertEx.True(ignored.Contains(".venv"));
        AssertEx.True(ignored.Contains("src/generated"));
        AssertEx.False(ignored.Contains("src/normal"));
        AssertEx.NotNull(runner.LastCommand);
        AssertEx.True(runner.LastCommand!.Arguments.Contains("--stdin"));
        AssertEx.Equal(".venv\0src/generated\0src/normal\0", runner.LastCommand.StandardInput);
    }

    private static GitStatusSnapshot Status(params GitFileStatus[] files) =>
        new(new GitBranchInfo { Head = "test" }, files);


    private sealed class RecordingRunner(GitCommandResult result) : IGitCommandRunner
    {
        public GitCommand? LastCommand { get; private set; }

        public Task<GitCommandResult> RunAsync(GitCommand command, CancellationToken cancellationToken = default)
        {
            LastCommand = command;
            return Task.FromResult(result);
        }
    }

    private sealed class TempTree : IDisposable
    {
        private TempTree(string root) => Root = root;
        public string Root { get; }

        public static TempTree Create()
        {
            var root = Path.Combine(Path.GetTempPath(), "winkero-filetree-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return new TempTree(root);
        }

        public void Dispose()
        {
            try { if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true); }
            catch { }
        }
    }
}
