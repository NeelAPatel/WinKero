using WinKero.Core.Models;
using WinKero.Core.Projects;
using WinKero.Core.Search;

namespace WinKero.Core.Tests;

internal static class SearchTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("search.fuzzy-prefers-basename-prefix", BasenamePrefix);
        yield return new("search.fuzzy-is-case-insensitive", CaseInsensitive);
        yield return new("project.resolver-prefers-pinned-directory", Pinned);
        yield return new("project.resolver-finds-nearest-git-root", NearestGitRoot);
    }

    private static Task BasenamePrefix()
    {
        var items = new[] { "src/services/TerminalService.cs", "docs/terminal-design.md", "src/TerminalPane.cs" };
        var ranked = FuzzyPathSearch.Rank("term", items);
        AssertEx.Equal("src/TerminalPane.cs", ranked[0].Value);
        return Task.CompletedTask;
    }

    private static Task CaseInsensitive()
    {
        var ranked = FuzzyPathSearch.Rank("MAIN", new[] { "src/MainWindow.xaml", "README.md" });
        AssertEx.Equal("src/MainWindow.xaml", ranked[0].Value);
        return Task.CompletedTask;
    }

    private static Task Pinned()
    {
        var resolved = ProjectDirectoryResolver.Resolve("C:/other", ProjectDirectoryMode.Pinned, "C:/pinned");
        AssertEx.Equal(Path.GetFullPath("C:/pinned"), resolved.Directory);
        AssertEx.True(resolved.IsPinned);
        return Task.CompletedTask;
    }

    private static Task NearestGitRoot()
    {
        using var temp = new TempDirectory();
        var repo = Path.Combine(temp.Path, "repo");
        var nested = Path.Combine(repo, "a", "b");
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        Directory.CreateDirectory(nested);
        var resolved = ProjectDirectoryResolver.Resolve(nested, ProjectDirectoryMode.Automatic, null);
        AssertEx.Equal(Path.GetFullPath(repo), resolved.Directory);
        AssertEx.True(resolved.IsGitRoot);
        return Task.CompletedTask;
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "winkero-search-tests", Guid.NewGuid().ToString("N"));
        public TempDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
    }
}
