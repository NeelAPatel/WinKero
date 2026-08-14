using WinKero.Core.Editor;
using WinKero.Core.Files;

namespace WinKero.IntegrationTests;

internal static class FileEditorIntegrationTests
{
    public static void Register()
    {
        TestHarness.Add("editor.external-clean-change-reloads", CleanExternalChangeReloadsAsync);
        TestHarness.Add("editor.dirty-external-change-never-overwrites", DirtyExternalConflictAsync);
        TestHarness.Add("editor.large-file-guard", LargeFileGuardAsync);
        TestHarness.Add("files.watcher-coalesces-change-and-rename", WatcherReportsChangesAsync);
    }

    private static async Task CleanExternalChangeReloadsAsync()
    {
        using var fixture = new TempDirectory();
        var path = Path.Combine(fixture.Path, "note.txt");
        await File.WriteAllTextAsync(path, "before");
        var service = new EditorDocumentService();
        var buffer = await service.OpenAsync(path);
        await File.WriteAllTextAsync(path, "after");
        var refreshed = await service.RefreshExternalStateAsync(buffer);
        AssertEx.Equal("after", refreshed.Text);
        AssertEx.False(refreshed.IsDirty);
        AssertEx.Equal(ExternalChangeState.None, refreshed.ExternalChange);
    }

    private static async Task DirtyExternalConflictAsync()
    {
        using var fixture = new TempDirectory();
        var path = Path.Combine(fixture.Path, "note.txt");
        await File.WriteAllTextAsync(path, "base");
        var service = new EditorDocumentService();
        var buffer = await service.OpenAsync(path);
        buffer = service.UpdateText(buffer, "mine");
        await File.WriteAllTextAsync(path, "theirs");
        var refreshed = await service.RefreshExternalStateAsync(buffer);
        AssertEx.Equal(ExternalChangeState.Conflict, refreshed.ExternalChange);
        AssertEx.Equal("mine", refreshed.Text);
        AssertEx.Equal("theirs", refreshed.ExternalText!);
        var threw = false;
        try { await service.SaveAsync(refreshed); } catch (ExternalFileConflictException) { threw = true; }
        AssertEx.True(threw, "Dirty buffer save must reject an unacknowledged disk change.");
        var saved = await service.SaveAsync(service.KeepMine(refreshed), overwriteExternal: true);
        AssertEx.False(saved.IsDirty);
        AssertEx.Equal("mine", await File.ReadAllTextAsync(path));
    }

    private static async Task LargeFileGuardAsync()
    {
        using var fixture = new TempDirectory();
        var path = Path.Combine(fixture.Path, "large.txt");
        await File.WriteAllBytesAsync(path, new byte[2048]);
        var service = new EditorDocumentService(1024);
        var threw = false;
        try { await service.OpenAsync(path); } catch (FileTooLargeException) { threw = true; }
        AssertEx.True(threw);
    }

    private static async Task WatcherReportsChangesAsync()
    {
        using var fixture = new TempDirectory();
        var path = Path.Combine(fixture.Path, "one.txt");
        await File.WriteAllTextAsync(path, "one");
        await using var watcher = new FileWatchService(fixture.Path, TimeSpan.FromMilliseconds(60));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.Changed += (_, paths) =>
        {
            lock (seen)
            {
                foreach (var item in paths) seen.Add(item);
                if (seen.Any(x => x.EndsWith("one.txt", StringComparison.OrdinalIgnoreCase)) && seen.Any(x => x.EndsWith("two.txt", StringComparison.OrdinalIgnoreCase))) completed.TrySetResult();
            }
        };
        var renamed = Path.Combine(fixture.Path, "two.txt");
        File.Move(path, renamed);
        await File.AppendAllTextAsync(renamed, "two");
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        lock (seen)
        {
            AssertEx.True(seen.Any(x => x.EndsWith("one.txt", StringComparison.OrdinalIgnoreCase)));
            AssertEx.True(seen.Any(x => x.EndsWith("two.txt", StringComparison.OrdinalIgnoreCase)));
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WinKero-FileTests-" + Guid.NewGuid().ToString("N"));
        public TempDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
    }
}
