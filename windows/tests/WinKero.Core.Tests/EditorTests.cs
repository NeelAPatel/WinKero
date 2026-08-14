using WinKero.Core.Editor;
using WinKero.Core.Files;

namespace WinKero.Core.Tests;

internal static class EditorTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("files.tree-includes-unicode-and-skips-dotgit-internals", TreeSnapshot);
        yield return new("editor.dirty-buffer-external-change-is-never-overwritten", DirtyExternalConflict);
        yield return new("editor.clean-buffer-external-change-reloads", CleanExternalReload);
        yield return new("editor.save-clears-dirty-state", Save);
        yield return new("editor.find-replace-is-deterministic", FindReplace);
        yield return new("editor.large-file-guardrail-rejects-oversized-file", LargeFileGuardrail);
        yield return new("highlight.csharp-recognizes-keyword-string-comment", CSharpHighlight);
        yield return new("highlight.json-recognizes-property", JsonHighlight);
        yield return new("highlight.markdown-recognizes-heading", MarkdownHighlight);
    }

    private static async Task TreeSnapshot()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Path, ".git", "objects"));
        await File.WriteAllTextAsync(Path.Combine(temp.Path, ".git", "config"), "x");
        Directory.CreateDirectory(Path.Combine(temp.Path, "src"));
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "src", "Ω.cs"), "class Ω {}");
        var tree = await FileTreeService.BuildSnapshotAsync(temp.Path, null);
        AssertEx.True(tree.Children.Any(c => c.Name == "src"));
        AssertEx.False(tree.Children.Any(c => c.Name == ".git"));
        var src = tree.Children.Single(c => c.Name == "src");
        AssertEx.Equal(0, src.Children.Count, "The root snapshot must stay shallow.");
        var srcChildren = await FileTreeService.EnumerateDirectoryAsync(temp.Path, src.FullPath);
        AssertEx.True(srcChildren.Any(c => c.Name == "Ω.cs"));
    }

    private static async Task DirtyExternalConflict()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "a.txt");
        await File.WriteAllTextAsync(path, "disk-1");
        var service = new EditorDocumentService();
        var buffer = await service.OpenAsync(path);
        buffer = service.UpdateText(buffer, "mine");
        await File.WriteAllTextAsync(path, "disk-2");
        buffer = await service.RefreshExternalStateAsync(buffer);
        AssertEx.True(buffer.IsDirty);
        AssertEx.Equal(ExternalChangeState.Conflict, buffer.ExternalChange);
        AssertEx.Equal("mine", buffer.Text);
        AssertEx.Equal("disk-2", buffer.ExternalText);
    }

    private static async Task CleanExternalReload()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "a.txt");
        await File.WriteAllTextAsync(path, "one");
        var service = new EditorDocumentService();
        var buffer = await service.OpenAsync(path);
        await File.WriteAllTextAsync(path, "two");
        buffer = await service.RefreshExternalStateAsync(buffer);
        AssertEx.Equal("two", buffer.Text);
        AssertEx.False(buffer.IsDirty);
        AssertEx.Equal(ExternalChangeState.None, buffer.ExternalChange);
    }

    private static async Task Save()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "a.txt");
        await File.WriteAllTextAsync(path, "one");
        var service = new EditorDocumentService();
        var buffer = service.UpdateText(await service.OpenAsync(path), "two");
        buffer = await service.SaveAsync(buffer);
        AssertEx.False(buffer.IsDirty);
        AssertEx.Equal("two", await File.ReadAllTextAsync(path));
    }

    private static Task FindReplace()
    {
        var matches = EditorTextOperations.FindAll("alpha beta ALPHA", "alpha", matchCase: false);
        AssertEx.Equal(2, matches.Count);
        var replaced = EditorTextOperations.ReplaceAll("alpha beta ALPHA", "alpha", "x", matchCase: false);
        AssertEx.Equal("x beta x", replaced.Text);
        AssertEx.Equal(2, replaced.Replacements);
        return Task.CompletedTask;
    }

    private static async Task LargeFileGuardrail()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "large.txt");
        await File.WriteAllBytesAsync(path, new byte[1025]);
        var service = new EditorDocumentService(maxFileBytes: 1024);
        await AssertEx.ThrowsAsync<FileTooLargeException>(() => service.OpenAsync(path));
    }

    private static Task CSharpHighlight()
    {
        var spans = SyntaxHighlighter.Tokenize("a.cs", "public string X = \"hi\"; // note");
        AssertEx.True(spans.Any(s => s.Kind == SyntaxTokenKind.Keyword && s.Text == "public"));
        AssertEx.True(spans.Any(s => s.Kind == SyntaxTokenKind.String));
        AssertEx.True(spans.Any(s => s.Kind == SyntaxTokenKind.Comment));
        return Task.CompletedTask;
    }

    private static Task JsonHighlight()
    {
        var spans = SyntaxHighlighter.Tokenize("a.json", "{ \"name\": 42 }");
        AssertEx.True(spans.Any(s => s.Kind == SyntaxTokenKind.Property && s.Text.Contains("name", StringComparison.Ordinal)));
        return Task.CompletedTask;
    }

    private static Task MarkdownHighlight()
    {
        var spans = SyntaxHighlighter.Tokenize("README.md", "# Heading\ntext");
        AssertEx.True(spans.Any(s => s.Kind == SyntaxTokenKind.Heading));
        return Task.CompletedTask;
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "winkero-editor-tests", Guid.NewGuid().ToString("N"));
        public TempDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
    }
}
