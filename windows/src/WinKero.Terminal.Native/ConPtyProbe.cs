using System.Text;
using EasyWindowsTerminalControl;
using EasyWindowsTerminalControl.Internals;

namespace WinKero.Terminal.Native;

/// <summary>
/// Headless ConPTY harness used by WinKero diagnostics/integration tests. It deliberately bypasses XAML rendering
/// while exercising the same TermPTY/ConPTY transport used by the shipping terminal control.
/// </summary>
public sealed class ConPtyProbe : IAsyncDisposable
{
    private readonly TermPTY _term;
    private readonly Task _processTask;
    private readonly StringBuilder _output = new();
    private readonly object _gate = new();
    private bool _disposed;

    private ConPtyProbe(TermPTY term, Task processTask)
    {
        _term = term;
        _processTask = processTask;
    }

    public int? ProcessId => _term.Process is ProcessFactory.WrappedProcess process ? process.Pid : null;
    public bool HasExited => _term.Process?.HasExited ?? false;

    public static async Task<ConPtyProbe> StartAsync(
        string executable,
        IReadOnlyList<string>? arguments = null,
        string? workingDirectory = null,
        int columns = 120,
        int rows = 40,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(executable)) throw new ArgumentException("Executable is required.", nameof(executable));
        if (columns <= 0 || rows <= 0) throw new ArgumentOutOfRangeException(nameof(columns));
        var command = WindowsCommandLine.Build(executable, arguments ?? []);
        var term = new TermPTY();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        term.TermReady += (_, _) => ready.TrySetResult();
        ConPtyProbe? probe = null;
        term.TerminalOutput += (_, e) =>
        {
            if (probe is null) return;
            lock (probe._gate) probe._output.Append(e.Data);
        };
        var task = Task.Run(() => term.Start(command, columns, rows, false, null, workingDirectory), CancellationToken.None);
        probe = new ConPtyProbe(term, task);
        try
        {
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
            return probe;
        }
        catch
        {
            await probe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public void Write(string input)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _term.WriteToTerm(input.AsSpan());
    }

    public void Resize(int columns, int rows)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (columns <= 0 || rows <= 0) throw new ArgumentOutOfRangeException(nameof(columns));
        _term.Resize(columns, rows);
    }

    public string SnapshotOutput()
    {
        lock (_gate) return _output.ToString();
    }

    public async Task<string> WaitForOutputAsync(Func<string, bool> predicate, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        while (true)
        {
            timeoutCts.Token.ThrowIfCancellationRequested();
            var snapshot = SnapshotOutput();
            if (predicate(snapshot)) return snapshot;
            if (_processTask.IsCompleted)
            {
                await _processTask.ConfigureAwait(false);
                snapshot = SnapshotOutput();
                if (predicate(snapshot)) return snapshot;
                throw new InvalidOperationException("ConPTY process exited before the expected output was observed.");
            }
            await Task.Delay(25, timeoutCts.Token).ConfigureAwait(false);
        }
    }

    public async Task WaitForExitAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var process = _term.Process
            ?? throw new InvalidOperationException("ConPTY process has not started.");

        // TermPTY.Start owns the complete transport lifetime, including its
        // blocking output pump. It is not equivalent to the child process
        // lifetime, so wait on the actual shell process here.
        await Task.Run(
                () => process.WaitForExit(),
                CancellationToken.None)
            .WaitAsync(timeout, cancellationToken)
            .ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try { _term.CloseStdinToApp(); } catch { }
        try { _term.StopExternalTermOnly(); } catch { }

        // Break the synchronous ConPTY output read after the child has exited
        // so the TermPTY.Start runner can unwind and dispose its native handles.
        try { _term.ConsoleOutStream?.Dispose(); } catch { }

        try { await _processTask.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false); } catch { }
        try { ((IDisposable)_term.Process)?.Dispose(); } catch { }
        GC.SuppressFinalize(this);
    }
}
