using System.Collections.Concurrent;

namespace WinKero.Core.Files;

public sealed class FileWatchService : IAsyncDisposable
{
    private const int MaxPendingPaths = 4096;

    private readonly string _root;
    private readonly string _gitMetadataPrefix;
    private readonly FileSystemWatcher _watcher;
    private readonly TimeSpan _debounce;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _pump;

    public event EventHandler<IReadOnlyList<string>>? Changed;

    public FileWatchService(string root, TimeSpan? debounce = null)
    {
        _root = Path.GetFullPath(root);
        _gitMetadataPrefix = Path.Combine(_root, ".git").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        _debounce = debounce ?? TimeSpan.FromMilliseconds(180);
        _watcher = new FileSystemWatcher(_root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            EnableRaisingEvents = true
        };
        _watcher.Changed += OnChange;
        _watcher.Created += OnChange;
        _watcher.Deleted += OnChange;
        _watcher.Renamed += OnRenamed;
        _watcher.Error += OnError;
        _pump = Task.Run(PumpAsync);
    }

    private void OnChange(object sender, FileSystemEventArgs e) => Queue(e.FullPath);

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        Queue(e.OldFullPath);
        Queue(e.FullPath);
    }

    private void OnError(object sender, ErrorEventArgs e) => Queue(_root, force: true);

    private void Queue(string path, bool force = false)
    {
        if (!force && IsGitMetadata(path))
        {
            if (!IsRelevantGitMetadata(path)) return;
            path = _root;
        }

        if (_pending.Count >= MaxPendingPaths)
        {
            _pending.Clear();
            _pending[_root] = DateTimeOffset.UtcNow;
            return;
        }

        _pending[path] = DateTimeOffset.UtcNow;
    }

    private bool IsGitMetadata(string path)
    {
        var full = Path.GetFullPath(path);
        var gitRoot = _gitMetadataPrefix.TrimEnd(Path.DirectorySeparatorChar);
        return string.Equals(full, gitRoot, StringComparison.OrdinalIgnoreCase) ||
               full.StartsWith(_gitMetadataPrefix, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsRelevantGitMetadata(string path)
    {
        var full = Path.GetFullPath(path);
        var gitRoot = _gitMetadataPrefix.TrimEnd(Path.DirectorySeparatorChar);
        if (string.Equals(full, gitRoot, StringComparison.OrdinalIgnoreCase)) return true;

        var relative = Path.GetRelativePath(gitRoot, full).Replace('\\', '/');
        return string.Equals(relative, "HEAD", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(relative, "index", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(relative, "index.lock", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(relative, "packed-refs", StringComparison.OrdinalIgnoreCase) ||
               relative.StartsWith("refs/", StringComparison.OrdinalIgnoreCase);
    }

    private async Task PumpAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try { await Task.Delay(_debounce, _cts.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }

            var cutoff = DateTimeOffset.UtcNow - _debounce;
            var ready = _pending.Where(kv => kv.Value <= cutoff).Select(kv => kv.Key).ToArray();
            foreach (var path in ready) _pending.TryRemove(path, out _);
            if (ready.Length > 0) Changed?.Invoke(this, ready);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _watcher.EnableRaisingEvents = false;
        _watcher.Changed -= OnChange;
        _watcher.Created -= OnChange;
        _watcher.Deleted -= OnChange;
        _watcher.Renamed -= OnRenamed;
        _watcher.Error -= OnError;
        _watcher.Dispose();
        _cts.Cancel();
        try { await _pump.ConfigureAwait(false); } catch (OperationCanceledException) { }
        _pending.Clear();
        _cts.Dispose();
    }
}
