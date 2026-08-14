using System.Collections.Concurrent;

namespace WinKero.Core.Files;

public sealed class FileWatchService : IAsyncDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly TimeSpan _debounce;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _pump;

    public event EventHandler<IReadOnlyList<string>>? Changed;

    public FileWatchService(string root, TimeSpan? debounce = null)
    {
        _debounce = debounce ?? TimeSpan.FromMilliseconds(180);
        _watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            EnableRaisingEvents = true
        };
        _watcher.Changed += OnChange;
        _watcher.Created += OnChange;
        _watcher.Deleted += OnChange;
        _watcher.Renamed += (_, e) => { Queue(e.OldFullPath); Queue(e.FullPath); };
        _watcher.Error += (_, _) => Queue(root);
        _pump = Task.Run(PumpAsync);
    }

    private void OnChange(object sender, FileSystemEventArgs e) => Queue(e.FullPath);
    private void Queue(string path) => _pending[path] = DateTimeOffset.UtcNow;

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
        _watcher.Dispose();
        _cts.Cancel();
        try { await _pump.ConfigureAwait(false); } catch (OperationCanceledException) { }
        _cts.Dispose();
    }
}
