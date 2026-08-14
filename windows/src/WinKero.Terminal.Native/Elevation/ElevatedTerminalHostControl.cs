using Microsoft.Terminal.Wpf;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinKero.Core.Models;
using WinKero.Core.Terminal;

namespace WinKero.Terminal.Native.Elevation;

public sealed class ElevatedTerminalHostControl : UserControl, IDisposable
{
    private readonly TerminalControl _terminal = new() { AutoResize = true };
    private readonly ElevatedTerminalConnection _connection;
    private readonly TerminalMetadataParser _metadata = new();
    private CursorShape _cursorShape;
    private bool _blinkCursor;
    private readonly BoundedTerminalHistoryBuffer _searchHistory = new(25_000);
    private readonly BoundedTerminalHistoryBuffer? _history;
    private readonly string? _historyFilePath;
    private readonly System.Threading.Timer? _historyTimer;
    private readonly SemaphoreSlim _historySaveGate = new(1, 1);
    private string _restoredHistory = string.Empty;
    private volatile bool _historyDirty;
    private bool _historyInjected;
    private bool _disposed;

    public ElevatedTerminalHostControl(ElevatedTerminalConnection connection, CursorShape cursorShape, bool blinkCursor, string themeId = "Campbell", string fontFamily = "Cascadia Mono", double fontSize = 13, bool restoreHistory = false, string? historyFilePath = null, int maxHistoryLines = 10_000)
    {
        _connection = connection;
        _cursorShape = cursorShape;
        _blinkCursor = blinkCursor;
        if (restoreHistory && !string.IsNullOrWhiteSpace(historyFilePath))
        {
            _historyFilePath = historyFilePath;
            _history = new BoundedTerminalHistoryBuffer(Math.Max(1, maxHistoryLines));
            _restoredHistory = TerminalHistoryFileStore.Load(historyFilePath);
            _historyTimer = new System.Threading.Timer(_ => _ = FlushHistoryAsync(), null, Timeout.Infinite, Timeout.Infinite);
        }
        _connection.TerminalOutput += ObserveOutput;
        _connection.Started += (_, _) => ApplyCursor();
        _metadata.TitleChanged += (_, value) => TitleChanged?.Invoke(this, value);
        _metadata.CurrentDirectoryChanged += (_, value) => CurrentDirectoryChanged?.Invoke(this, value);
        _terminal.SetTheme(TerminalThemeCatalog.Create(themeId, cursorShape, blinkCursor), fontFamily, (short)Math.Clamp(Math.Round(fontSize), 8, 32));
        _terminal.Connection = _connection;
        Content = _terminal;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
    }

    public event EventHandler<string>? TitleChanged;
    public event EventHandler<string>? CurrentDirectoryChanged;
    public int HelperProcessId => _connection.HelperProcessId;
    public string TakeSelectedText() => _terminal.GetSelectedText();
    public IReadOnlyList<TerminalHistoryMatch> SearchOutput(string query, int maxResults = 100) => TerminalHistorySearch.FindLines(_searchHistory.GetText(), query, maxResults);

    public void ApplyAppearance(string themeId, string fontFamily, double fontSize, CursorShape cursorShape, bool blinkCursor)
    {
        if (_disposed) return;
        _cursorShape = cursorShape;
        _blinkCursor = blinkCursor;
        _terminal.SetTheme(TerminalThemeCatalog.Create(themeId, cursorShape, blinkCursor), fontFamily, (short)Math.Clamp(Math.Round(fontSize), 8, 32));
        _connection.InjectOutput(TerminalCursorSequence.Build(cursorShape, blinkCursor));
    }

    private void ObserveOutput(object? sender, TerminalOutputEventArgs e)
    {
        _metadata.Push(e.Data);
        var plain = TerminalHistorySanitizer.ToPlainText(e.Data);
        if (plain.Length > 0) _searchHistory.Append(plain);
        if (_history is not null && plain.Length > 0)
        {
            _history.Append(plain); _historyDirty = true; _historyTimer?.Change(2000, Timeout.Infinite);
        }
    }

    private void ApplyCursor()
    {
        _connection.InjectOutput(TerminalCursorSequence.Build(_cursorShape, _blinkCursor));
        if (!_historyInjected && !string.IsNullOrWhiteSpace(_restoredHistory))
        {
            _historyInjected = true;
            _connection.InjectOutput("\r\n\x1b[2m──────── Session Contents Restored ────────\x1b[0m\r\n");
            _connection.InjectOutput(_restoredHistory.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal));
            _connection.InjectOutput("\r\n\x1b[2m──────── Fresh Shell ──────────────────────\x1b[0m\r\n");
        }
    }

    private async Task FlushHistoryAsync()
    {
        if (!_historyDirty || _history is null || string.IsNullOrWhiteSpace(_historyFilePath)) return;
        await _historySaveGate.WaitAsync().ConfigureAwait(false);
        try { if (_historyDirty) { await TerminalHistoryFileStore.SaveAsync(_historyFilePath, _history.GetText()).ConfigureAwait(false); _historyDirty = false; } }
        catch { }
        finally { _historySaveGate.Release(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _historyTimer?.Dispose();
        if (_historyDirty) try { FlushHistoryAsync().GetAwaiter().GetResult(); } catch { }
        _historySaveGate.Dispose();
        _connection.TerminalOutput -= ObserveOutput;
        _terminal.Connection = null!;
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
