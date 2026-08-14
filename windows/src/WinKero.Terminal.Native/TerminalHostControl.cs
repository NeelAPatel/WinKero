using System.Text;
using EasyWindowsTerminalControl;
using EasyWindowsTerminalControl.Internals;
using Microsoft.Terminal.Wpf;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinKero.Core.Models;
using WinKero.Core.Terminal;
using WinKero.Terminal.Native.ProcessHosting;

namespace WinKero.Terminal.Native;

/// <summary>
/// Normal terminal host.
/// WinKero owns the TerminalControl + TermPTY lifecycle directly.
/// </summary>
public sealed class TerminalHostControl : UserControl, IDisposable
{
    private const int StartupBufferLimit = 1024 * 1024;

    private readonly TerminalControl _terminal = new()
    {
        // Important:
        // do not allow the renderer to resize ConPTY until we have a valid
        // non-zero terminal geometry.
        AutoResize = false
    };

    private TermPTY _connection;

    private readonly TerminalMetadataParser _metadata = new();
    private readonly TerminalLaunchRequest _request;
    private readonly string? _descriptorPath;

    private readonly string _commandLine;
    private readonly string? _workingDirectory;

    private readonly BoundedTerminalHistoryBuffer _searchHistory = new(25_000);
    private readonly BoundedTerminalHistoryBuffer? _history;
    private readonly string? _historyFilePath;
    private readonly System.Threading.Timer? _historyTimer;
    private readonly SemaphoreSlim _historySaveGate = new(1, 1);

    private readonly object _startupGate = new();
    private readonly StringBuilder _startupOutput = new();

    private Task? _runnerTask;

    private string _restoredHistory = string.Empty;

    private CursorShape _cursorShape;
    private bool _blinkCursor;

    private volatile bool _historyDirty;
    private bool _historyInjected;

    private bool _rendererAttached;
    private bool _autoResizeEnabled;
    private int _rendererAttachQueued;

    private bool _disposed;

    public TerminalHostControl(TerminalLaunchRequest request)
    {
        if (request.LaunchMode != ShellLaunchMode.Normal)
            throw new InvalidOperationException(
                "Administrator terminals must be created through WinKero.ElevatedHost.");

        _request = request;
        _cursorShape = request.CursorShape;
        _blinkCursor = request.BlinkCursor;

        var directWorkingDirectory = ResolveWorkingDirectory(request);

        PreparedShellLaunch prepared;

        if (request.Profile.EnvironmentOverrides.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(request.ProcessHostPath) ||
                string.IsNullOrWhiteSpace(request.LaunchDescriptorDirectory))
            {
                throw new InvalidOperationException(
                    "A WinKero ProcessHost path and launch descriptor directory are required for shell environment overrides.");
            }

            prepared = ShellLaunchPreparation.Prepare(
                request.Profile,
                directWorkingDirectory,
                request.ProcessHostPath,
                request.LaunchDescriptorDirectory);
        }
        else
        {
            prepared = new PreparedShellLaunch(
                request.Profile.ExecutablePath,
                request.Profile.Arguments,
                directWorkingDirectory);
        }

        _descriptorPath = prepared.DescriptorPath;
        _commandLine = WindowsCommandLine.Build(
            prepared.ExecutablePath,
            prepared.Arguments);

        _workingDirectory = prepared.WorkingDirectory;

        if (request.RestoreHistory &&
            !string.IsNullOrWhiteSpace(request.HistoryFilePath))
        {
            _historyFilePath = request.HistoryFilePath;

            _history = new BoundedTerminalHistoryBuffer(
                Math.Max(1, request.MaxHistoryLines));

            _restoredHistory = TerminalHistoryFileStore.Load(
                _historyFilePath);

            _historyTimer = new System.Threading.Timer(
                _ => _ = FlushHistoryAsync(),
                null,
                Timeout.Infinite,
                Timeout.Infinite);
        }

        _connection = CreateConnection();

        // TerminalMetadataParser is fed by TermPTY's background output loop.
        // Never propagate metadata events directly from that worker thread:
        // consumers update WinUI state and must run on the UI DispatcherQueue.
        _metadata.TitleChanged += (_, value) =>
            DispatchMetadata(() =>
                TitleChanged?.Invoke(this, value));

        _metadata.CurrentDirectoryChanged += (_, value) =>
            DispatchMetadata(() =>
                CurrentDirectoryChanged?.Invoke(this, value));
        // Native terminal HWND is not guaranteed to exist in the constructor.
        // Initial theme/geometry is established after Loaded.
        Content = _terminal;

        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        Loaded += OnLoaded;
        _terminal.SizeChanged += OnTerminalSizeChanged;
    }

    public event EventHandler<string>? TitleChanged;
    public event EventHandler<string>? CurrentDirectoryChanged;

    public string? CurrentTitle => _metadata.LastTitle;

    public string? CurrentDirectory =>
        _metadata.LastCurrentDirectory ?? _request.WorkingDirectory;

    public bool HasExited =>
        _connection.Process?.HasExited ?? false;

    public int? ProcessId =>
        _connection.Process is ProcessFactory.WrappedProcess process
            ? process.Pid
            : null;

    public void WriteInput(string value)
    {
        ThrowIfDisposed();
        _connection.WriteToTerm(value.AsSpan());
    }

    public string TakeSelectedText() =>
        _terminal.GetSelectedText();

    public IReadOnlyList<TerminalHistoryMatch> SearchOutput(
        string query,
        int maxResults = 100) =>
        TerminalHistorySearch.FindLines(
            _searchHistory.GetText(),
            query,
            maxResults);

    public void ApplyCursor()
    {
        if (_disposed || !_rendererAttached)
            return;

        _connection.WriteToUITerminal(
            TerminalCursorSequence.Build(
                _cursorShape,
                _blinkCursor));
    }

    public void ApplyAppearance(
        string themeId,
        string fontFamily,
        double fontSize,
        CursorShape cursorShape,
        bool blinkCursor)
    {
        ThrowIfDisposed();

        _cursorShape = cursorShape;
        _blinkCursor = blinkCursor;

        _terminal.SetTheme(
            TerminalThemeCatalog.Create(
                themeId,
                cursorShape,
                blinkCursor),
            fontFamily,
            (short)Math.Clamp(Math.Round(fontSize), 8, 32));

        ApplyCursor();
    }

    public Task RestartAsync()
    {
        ThrowIfDisposed();

        var oldConnection = _connection;

        try
        {
            if (_rendererAttached)
                _terminal.Connection = null!;
        }
        catch
        {
        }

        DetachConnection(oldConnection);
        StopConnection(oldConnection);

        lock (_startupGate)
        {
            _startupOutput.Clear();
            _rendererAttached = false;
            _autoResizeEnabled = false;
        }

        Interlocked.Exchange(
            ref _rendererAttachQueued,
            0);

        _terminal.AutoResize = false;

        _connection = CreateConnection();
        _runnerTask = null;

        StartConnection();

        return Task.CompletedTask;
    }

    public void Stop()
    {
        if (_disposed)
            return;

        StopConnection(_connection);
    }

    private TermPTY CreateConnection()
    {
        var connection = new TermPTY();

        connection.InterceptOutputToUITerminal = InterceptOutput;
        connection.TermReady += OnTermReady;

        return connection;
    }

    private void DetachConnection(TermPTY connection)
    {
        connection.TermReady -= OnTermReady;
        connection.InterceptOutputToUITerminal = null;
    }
    private async void OnLoaded(
        object sender,
        RoutedEventArgs e)
    {
        Diag(
            $"LOADED_PRE_THEME actual={ActualWidth}x{ActualHeight} terminal={_terminal.ActualWidth}x{_terminal.ActualHeight} cols={_terminal.Columns} rows={_terminal.Rows}");

        // HwndHost/native child creation can trail the XAML Loaded event.
        // Retry initialization briefly instead of starting ConPTY against a
        // renderer with a 0x0 character grid.
        for (var attempt = 1; attempt <= 40; attempt++)
        {
            if (_disposed)
                return;

            _terminal.SetTheme(
                TerminalThemeCatalog.Create(
                    _request.ThemeId,
                    _cursorShape,
                    _blinkCursor),
                _request.FontFamily,
                (short)Math.Clamp(
                    Math.Round(_request.FontSize),
                    8,
                    32));

            Diag(
                $"GEOMETRY attempt={attempt} actual={_terminal.ActualWidth}x{_terminal.ActualHeight} cols={_terminal.Columns} rows={_terminal.Rows}");

            if (_terminal.Columns > 0 &&
                _terminal.Rows > 0)
            {
                break;
            }

            await Task.Delay(50);
        }

        Diag(
            $"LOADED_POST_THEME actual={ActualWidth}x{ActualHeight} terminal={_terminal.ActualWidth}x{_terminal.ActualHeight} cols={_terminal.Columns} rows={_terminal.Rows}");

        StartConnection();
    }

    private void StartConnection()
    {
        Diag(
            $"START requested disposed={_disposed} existingRunner={_runnerTask is not null} command=[{_commandLine}] cwd=[{_workingDirectory}] cols={_terminal.Columns} rows={_terminal.Rows}");

        if (_disposed || _runnerTask is not null)
        {
            Diag("START skipped.");
            return;
        }

        var connection = _connection;

        // TerminalControl may report zero columns/rows during the first layout pass.
        // Never create or resize ConPTY with zero geometry.
        var columns = _terminal.Columns > 0
            ? _terminal.Columns
            : 120;

        var rows = _terminal.Rows > 0
            ? _terminal.Rows
            : 40;

        _runnerTask = Task.Run(() =>
        {
            try
            {
                Diag(
                    $"RUNNER entering command=[{_commandLine}] cwd=[{_workingDirectory}] size={columns}x{rows}");

                connection.Start(
                    _commandLine,
                    columns,
                    rows,
                    false,
                    null,
                    _workingDirectory);

                Diag("RUNNER returned normally.");
            }
            catch (Exception ex)
            {
                Diag(
                    $"RUNNER FAILED:{Environment.NewLine}{ex}");

                throw;
            }
        });
    }

    private void InterceptOutput(
        ref Span<char> output)
    {
        Diag(
            $"OUTPUT len={output.Length} rendererAttached={_rendererAttached}");

        _metadata.Push(output);

        var plain =
            TerminalHistorySanitizer.ToPlainText(output);

        if (plain.Length > 0)
            _searchHistory.Append(plain);

        if (_history is not null &&
            plain.Length > 0)
        {
            _history.Append(plain);
            _historyDirty = true;

            _historyTimer?.Change(
                2000,
                Timeout.Infinite);
        }

        var needsAttach = false;

        lock (_startupGate)
        {
            if (!_rendererAttached)
            {
                var remaining =
                    StartupBufferLimit - _startupOutput.Length;

                if (remaining > 0)
                {
                    var count =
                        Math.Min(remaining, output.Length);

                    _startupOutput.Append(
                        output[..count]);
                }

                // Do not emit pre-attachment output yet.
                // We replay it after TerminalControl is safely connected.
                output = output[..0];

                needsAttach = true;
            }
        }

        if (needsAttach)
            QueueRendererAttach(_connection);
    }

    private void OnTermReady(
        object? sender,
        EventArgs e)
    {
        if (sender is not TermPTY connection)
            return;

        var pid =
            connection.Process is ProcessFactory.WrappedProcess process
                ? process.Pid
                : (int?)null;

        Diag(
            $"TERM_READY pid={pid?.ToString() ?? "<unknown>"} exited={connection.Process?.HasExited}");

        // A normal interactive shell should emit a prompt and attach through
        // InterceptOutput. Silent shells still need an input surface, so use
        // a delayed fallback rather than attaching during process startup.
        _ = AttachSilentShellFallbackAsync(connection);
    }

    private async Task AttachSilentShellFallbackAsync(
        TermPTY connection)
    {
        await Task.Delay(1500).ConfigureAwait(false);

        if (_disposed ||
            !ReferenceEquals(connection, _connection) ||
            _rendererAttached)
        {
            return;
        }

        QueueRendererAttach(connection);
    }

    private void QueueRendererAttach(
        TermPTY connection)
    {
        Diag(
            $"ATTACH_QUEUE requested disposed={_disposed} current={ReferenceEquals(connection, _connection)} attached={_rendererAttached} queued={_rendererAttachQueued}");

        if (_disposed ||
            !ReferenceEquals(connection, _connection) ||
            _rendererAttached)
        {
            Diag("ATTACH_QUEUE skipped.");
            return;
        }

        if (Interlocked.Exchange(
                ref _rendererAttachQueued,
                1) != 0)
        {
            return;
        }

        var queued = DispatcherQueue.TryEnqueue(() =>
        {
            Diag(
                $"ATTACH_DISPATCH entered hasThreadAccess={DispatcherQueue.HasThreadAccess}");

            Interlocked.Exchange(
                ref _rendererAttachQueued,
                0);

            try
            {
                AttachRenderer(connection);
            }
            catch (Exception ex)
            {
                Diag(
                    $"ATTACH FAILED:{Environment.NewLine}{ex}");
            }
        });

        Diag($"ATTACH_QUEUE TryEnqueue={queued}");

        if (!queued)
        {
            Interlocked.Exchange(
                ref _rendererAttachQueued,
                0);
        }
    }

    private void AttachRenderer(
        TermPTY connection)
    {
        Diag(
            $"ATTACH_ENTER disposed={_disposed} current={ReferenceEquals(connection, _connection)} terminalLoaded={_terminal.IsLoaded} actual={_terminal.ActualWidth}x{_terminal.ActualHeight} cols={_terminal.Columns} rows={_terminal.Rows}");

        if (_disposed ||
            !ReferenceEquals(connection, _connection))
        {
            Diag("ATTACH_ENTER skipped.");
            return;
        }

        lock (_startupGate)
        {
            if (_rendererAttached)
            {
                Diag("ATTACH_ENTER already attached.");
                return;
            }

            // The critical difference from EasyTerminalControl:
            //
            // 1. process/ConPTY already exists
            // 2. the child has normally produced real output
            // 3. AutoResize is still disabled
            // 4. no zero-size TermReady resize occurs

            Diag("CONNECTION_SET beginning.");

            _terminal.Connection = connection;

            Diag(
                $"CONNECTION_SET complete cols={_terminal.Columns} rows={_terminal.Rows}");

            connection.Win32DirectInputMode(true);

            Diag("WIN32_INPUT_MODE emitted.");

            InjectRestoredHistory(connection);

            if (_startupOutput.Length > 0)
            {
                var startupText =
                    _startupOutput.ToString();

                Diag(
                    $"STARTUP_REPLAY chars={startupText.Length}");

                _startupOutput.Clear();

                connection.WriteToUITerminal(
                    startupText);

                Diag("STARTUP_REPLAY complete.");
            }
            else
            {
                Diag("STARTUP_REPLAY empty.");
            }

            // Diagnostic marker: if the renderer is actually consuming
            // ITerminalConnection output, this must be visible.
            connection.WriteToUITerminal(
                "`r`nWINKERO_RENDER_DIAGNOSTIC`r`n");

            Diag("RENDER_DIAGNOSTIC emitted.");

            connection.WriteToUITerminal(
                TerminalCursorSequence.Build(
                    _cursorShape,
                    _blinkCursor));

            _rendererAttached = true;

            Diag(
                $"ATTACH_COMPLETE cols={_terminal.Columns} rows={_terminal.Rows}");
        }

        EnableAutoResizeIfValid();

        Diag(
            $"ATTACH_POST_RESIZE autoResize={_terminal.AutoResize} cols={_terminal.Columns} rows={_terminal.Rows}");
    }

    private void OnTerminalSizeChanged(
        object sender,
        SizeChangedEventArgs e)
    {
        EnableAutoResizeIfValid();
    }

    private void EnableAutoResizeIfValid()
    {
        if (_disposed ||
            !_rendererAttached ||
            _autoResizeEnabled)
        {
            return;
        }

        var columns = _terminal.Columns;
        var rows = _terminal.Rows;

        Diag(
            $"RESIZE_CHECK attached={_rendererAttached} auto={_autoResizeEnabled} actual={_terminal.ActualWidth}x{_terminal.ActualHeight} cols={columns} rows={rows}");

        if (columns <= 0 || rows <= 0)
        {
            Diag("RESIZE_CHECK waiting for valid geometry.");
            return;
        }

        // Explicit first resize is only allowed once geometry is valid.
        _connection.Resize(
            columns,
            rows);

        _terminal.AutoResize = true;
        _autoResizeEnabled = true;
    }

    private void InjectRestoredHistory(
        TermPTY connection)
    {
        if (_historyInjected ||
            string.IsNullOrWhiteSpace(_restoredHistory))
        {
            return;
        }

        _historyInjected = true;

        var normalized =
            _restoredHistory
                .Replace(
                    "\r\n",
                    "\n",
                    StringComparison.Ordinal)
                .Replace(
                    "\n",
                    "\r\n",
                    StringComparison.Ordinal);

        connection.WriteToUITerminal(
            "\r\n\x1b[2m──────── Session Contents Restored ────────\x1b[0m\r\n");

        connection.WriteToUITerminal(
            normalized);

        connection.WriteToUITerminal(
            "\r\n\x1b[2m──────── Fresh Shell ──────────────────────\x1b[0m\r\n");
    }

    private static void StopConnection(
        TermPTY connection)
    {
        try
        {
            connection.CloseStdinToApp();
        }
        catch
        {
        }

        try
        {
            connection.StopExternalTermOnly();
        }
        catch
        {
        }

        // TermPTY's output loop is synchronous. Closing the stream lets
        // the runner unwind after the child is terminated.
        try
        {
            connection.ConsoleOutStream?.Dispose();
        }
        catch
        {
        }
    }

    private async Task FlushHistoryAsync()
    {
        if (!_historyDirty ||
            _history is null ||
            string.IsNullOrWhiteSpace(_historyFilePath))
        {
            return;
        }

        await _historySaveGate
            .WaitAsync()
            .ConfigureAwait(false);

        try
        {
            if (!_historyDirty)
                return;

            var snapshot =
                _history.GetText();

            await TerminalHistoryFileStore
                .SaveAsync(
                    _historyFilePath,
                    snapshot)
                .ConfigureAwait(false);

            _historyDirty = false;
        }
        catch
        {
        }
        finally
        {
            _historySaveGate.Release();
        }
    }

    private static string? ResolveWorkingDirectory(
        TerminalLaunchRequest request) =>
        request.Profile.StartingDirectoryPolicy switch
        {
            StartingDirectoryPolicy.Custom
                when !string.IsNullOrWhiteSpace(
                    request.Profile.CustomStartingDirectory)
                => Environment.ExpandEnvironmentVariables(
                    request.Profile.CustomStartingDirectory),

            StartingDirectoryPolicy.ProfileDefault
                => null,

            _ => request.WorkingDirectory
        };

    private void DispatchMetadata(Action action)
    {
        if (_disposed)
            return;

        if (DispatcherQueue.HasThreadAccess)
        {
            action();
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_disposed)
                action();
        });
    }

    private static readonly object DiagnosticGate = new();

    private static void Diag(string message)
    {
        try
        {
            lock (DiagnosticGate)
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(
                        System.IO.Path.GetTempPath(),
                        "winkero-terminal-host.log"),
                    $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
            }
        }
        catch
        {
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        Loaded -= OnLoaded;
        _terminal.SizeChanged -= OnTerminalSizeChanged;

        try
        {
            if (_rendererAttached)
                _terminal.Connection = null!;
        }
        catch
        {
        }

        DetachConnection(_connection);
        StopConnection(_connection);

        _historyTimer?.Dispose();

        if (_historyDirty)
        {
            try
            {
                FlushHistoryAsync()
                    .GetAwaiter()
                    .GetResult();
            }
            catch
            {
            }
        }

        _historySaveGate.Dispose();

        if (_descriptorPath is not null &&
            File.Exists(_descriptorPath))
        {
            try
            {
                File.Delete(_descriptorPath);
            }
            catch
            {
            }
        }

        Content = null;

        GC.SuppressFinalize(this);
    }
}
