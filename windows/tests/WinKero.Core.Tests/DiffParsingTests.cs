using WinKero.Core.Diff;
using WinKero.Core.Models;

namespace WinKero.Core.Tests;

internal static class DiffParsingTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("diff.unified-parser-maps-line-numbers", Unified);
        yield return new("diff.parser-detects-renames", Rename);
        yield return new("diff.parser-detects-binary", Binary);
        yield return new("diff.edit-eligibility-only-working-tree-text", Eligibility);
    }

    private static Task Unified()
    {
        var text = "diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -1,2 +1,3 @@\n one\n-old\n+new\n+three\n";
        var doc = UnifiedDiffParser.Parse(text);
        var hunk = doc.Files.Single().Hunks.Single();
        AssertEx.Equal(4, hunk.Lines.Count);
        AssertEx.Equal(1, hunk.Lines[0].OldLineNumber);
        AssertEx.Equal(1, hunk.Lines[0].NewLineNumber);
        AssertEx.Equal(DiffLineKind.Removed, hunk.Lines[1].Kind);
        AssertEx.Equal(DiffLineKind.Added, hunk.Lines[2].Kind);
        return Task.CompletedTask;
    }

    private static Task Rename()
    {
        var text = "diff --git a/old name.txt b/new name.txt\nsimilarity index 100%\nrename from old name.txt\nrename to new name.txt\n";
        var file = UnifiedDiffParser.Parse(text).Files.Single();
        AssertEx.True(file.IsRename);
        AssertEx.Equal("old name.txt", file.OldPath);
        AssertEx.Equal("new name.txt", file.NewPath);
        return Task.CompletedTask;
    }

    private static Task Binary()
    {
        var text = "diff --git a/a.png b/a.png\nBinary files a/a.png and b/a.png differ\n";
        AssertEx.True(UnifiedDiffParser.Parse(text).Files.Single().IsBinary);
        return Task.CompletedTask;
    }

    private static Task Eligibility()
    {
        AssertEx.True(DiffEligibility.CanEdit(DiffSourceKind.WorkingTree, isBinary: false));
        AssertEx.False(DiffEligibility.CanEdit(DiffSourceKind.Staged, isBinary: false));
        AssertEx.False(DiffEligibility.CanEdit(DiffSourceKind.Commit, isBinary: false));
        AssertEx.False(DiffEligibility.CanEdit(DiffSourceKind.WorkingTree, isBinary: true));
        return Task.CompletedTask;
    }
}
