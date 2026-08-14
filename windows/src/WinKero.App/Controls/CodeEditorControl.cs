using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;
using Microsoft.UI.Text;
using WinKero.App.Services;
using WinKero.Core.Editor;
using WinKero.Core.Files;

namespace WinKero.App.Controls;

public sealed class CodeEditorControl : UserControl, IDisposable
{
    private readonly AppServices _services;
    private string _path;
    private readonly Action<string, string> _showError;
    private readonly RichEditBox _editor = new() { AcceptsReturn = true, IsSpellCheckEnabled = false, IsTextPredictionEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
    private readonly InfoBar _externalInfo = new() { IsOpen = false, IsClosable = true };
    private readonly Grid _findBar = new() { Visibility = Visibility.Collapsed, Padding = new Thickness(6), ColumnSpacing = 6 };
    private readonly TextBox _find = new() { PlaceholderText = "Find", MinWidth = 150 };
    private readonly TextBox _replace = new() { PlaceholderText = "Replace", MinWidth = 150 };
    private EditorBuffer? _buffer;
    private FileWatchService? _watcher;
    private CancellationTokenSource? _highlightCts;
    private bool _updatingDocument;
    private string _lineEnding = "\n";
    private bool _disposed;

    public CodeEditorControl(AppServices services, string path, Action<string, string> showError)
    {
        _services = services; _path = System.IO.Path.GetFullPath(path); _showError = showError;
        BuildUi();
        Loaded += async (_, _) => await LoadAsync();
        // PaneWorkspaceControl owns this control's lifetime. WinUI raises Unloaded during benign
        // reparenting (tab/project switches and split layout updates), so Unloaded must not dispose
        // a dirty buffer or its file watcher.
    }

    public bool IsDirty => _buffer?.IsDirty == true;
    public string Path => _path;

    public void ApplySettings(WinKero.Core.Models.AppSettings settings)
    {
        _editor.FontFamily = new FontFamily(settings.FontFamily);
        _editor.FontSize = settings.FontSize;
        _editor.FontWeight = settings.FontWeight switch
        {
            WinKero.Core.Models.FontWeightChoice.Light => Microsoft.UI.Text.FontWeights.Light,
            WinKero.Core.Models.FontWeightChoice.Medium => Microsoft.UI.Text.FontWeights.Medium,
            WinKero.Core.Models.FontWeightChoice.SemiBold => Microsoft.UI.Text.FontWeights.SemiBold,
            WinKero.Core.Models.FontWeightChoice.Bold => Microsoft.UI.Text.FontWeights.Bold,
            _ => Microsoft.UI.Text.FontWeights.Normal
        };
        _editor.TextWrapping = settings.WrapEditorLines ? TextWrapping.Wrap : TextWrapping.NoWrap;
        ScrollViewer.SetHorizontalScrollBarVisibility(_editor, settings.WrapEditorLines ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
    }

    private void BuildUi()
    {
        var root = new Grid(); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _externalInfo.Severity = InfoBarSeverity.Warning; root.Children.Add(_externalInfo);
        _findBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); _findBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); _findBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); _findBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); _findBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _findBar.Children.Add(_find); Grid.SetColumn(_replace, 1); _findBar.Children.Add(_replace);
        var next = new Button { Content = "Next", Padding = new Thickness(8, 3, 8, 3) }; next.Click += (_, _) => FindNext(); Grid.SetColumn(next, 2); _findBar.Children.Add(next);
        var all = new Button { Content = "Replace All", Padding = new Thickness(8, 3, 8, 3) }; all.Click += (_, _) => ReplaceAll(); Grid.SetColumn(all, 3); _findBar.Children.Add(all);
        var close = new Button { Content = new SymbolIcon(Symbol.Cancel), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(7, 3, 7, 3) }; close.Click += (_, _) => _findBar.Visibility = Visibility.Collapsed; Grid.SetColumn(close, 4); _findBar.Children.Add(close); Grid.SetRow(_findBar, 1); root.Children.Add(_findBar);
        ApplySettings(_services.Settings);
        _editor.TextChanged += Editor_TextChanged; Grid.SetRow(_editor, 2); root.Children.Add(_editor); Content = root;
        AddShortcut(VirtualKey.S, VirtualKeyModifiers.Control, async () => await SaveAsync());
        AddShortcut(VirtualKey.F, VirtualKeyModifiers.Control, ShowFind);
        AddShortcut(VirtualKey.H, VirtualKeyModifiers.Control, ShowReplace);
    }

    private void AddShortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action action)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers }; accelerator.Invoked += (_, e) => { action(); e.Handled = true; }; _editor.KeyboardAccelerators.Add(accelerator);
    }

    private async Task LoadAsync()
    {
        if (_buffer is not null || _disposed) return;
        try
        {
            _buffer = await _services.Editor.OpenAsync(_path); _lineEnding = DetectLineEnding(_buffer.Text); SetDocumentText(_buffer.Text); await HighlightAsync();
            ResetWatcher();
        }
        catch (Exception ex) { _showError("Could not open file", ex.Message); _editor.IsReadOnly = true; }
    }

    public void RetargetPath(string newPath)
    {
        if (_disposed) return;
        var full = System.IO.Path.GetFullPath(newPath);
        if (string.Equals(full, _path, StringComparison.OrdinalIgnoreCase)) return;
        _path = full;
        if (_buffer is not null)
            _buffer = _buffer with { Path = full, ExternalChange = ExternalChangeState.None, ExternalText = null };
        ResetWatcher();
    }

    private void ResetWatcher()
    {
        if (_watcher is not null)
        {
            _watcher.Changed -= Watcher_Changed;
            _ = _watcher.DisposeAsync();
            _watcher = null;
        }
        var directory = System.IO.Path.GetDirectoryName(_path);
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;
        _watcher = new FileWatchService(directory, TimeSpan.FromMilliseconds(220));
        _watcher.Changed += Watcher_Changed;
    }

    private void Editor_TextChanged(object sender, RoutedEventArgs e)
    {
        if (_updatingDocument || _buffer is null) return;
        var text = GetDocumentText(); _buffer = _services.Editor.UpdateText(_buffer, text); _ = HighlightAsync();
    }

    private async void Watcher_Changed(object? sender, IReadOnlyList<string> paths)
    {
        if (_disposed || _buffer is null || !paths.Any(p => string.Equals(System.IO.Path.GetFullPath(p), _path, StringComparison.OrdinalIgnoreCase))) return;
        await DispatcherQueue.EnqueueAsync(async () => await RefreshExternalAsync());
    }

    private async Task RefreshExternalAsync()
    {
        if (_buffer is null) return;
        try
        {
            var before = _buffer; _buffer = await _services.Editor.RefreshExternalStateAsync(_buffer);
            if (_buffer.ExternalChange == ExternalChangeState.Conflict) ShowExternalConflict();
            else if (_buffer.ExternalChange == ExternalChangeState.Missing) { _externalInfo.Title = "File was removed on disk"; _externalInfo.Message = "Your current buffer is preserved."; _externalInfo.IsOpen = true; }
            else if (!_buffer.IsDirty && before.Text != _buffer.Text) { _lineEnding = DetectLineEnding(_buffer.Text); SetDocumentText(_buffer.Text); await HighlightAsync(); }
        }
        catch (Exception ex) { _showError("Could not refresh file", ex.Message); }
    }

    private void ShowExternalConflict()
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var reload = new Button { Content = "Reload" }; reload.Click += (_, _) => { if (_buffer is null) return; _buffer = _services.Editor.ReloadExternal(_buffer); SetDocumentText(_buffer.Text); _externalInfo.IsOpen = false; _ = HighlightAsync(); };
        var keep = new Button { Content = "Keep Mine" }; keep.Click += (_, _) => { if (_buffer is null) return; _buffer = _services.Editor.KeepMine(_buffer); _externalInfo.IsOpen = false; };
        content.Children.Add(reload); content.Children.Add(keep); _externalInfo.Title = "File changed on disk"; _externalInfo.Message = "Your unsaved buffer was not overwritten."; _externalInfo.Content = content; _externalInfo.IsOpen = true;
    }

    public async Task<bool> SaveAsync(bool overwriteExternal = false)
    {
        if (_buffer is null) return true;
        try
        {
            _buffer = await _services.Editor.SaveAsync(_buffer, overwriteExternal);
            _externalInfo.IsOpen = false;
            return !_buffer.IsDirty;
        }
        catch (ExternalFileConflictException)
        {
            await RefreshExternalAsync();
            return false;
        }
        catch (Exception ex)
        {
            _showError("Could not save file", ex.Message);
            return false;
        }
    }

    private void ShowFind() { _findBar.Visibility = Visibility.Visible; _replace.Visibility = Visibility.Collapsed; _find.Focus(FocusState.Programmatic); }
    private void ShowReplace() { _findBar.Visibility = Visibility.Visible; _replace.Visibility = Visibility.Visible; _find.Focus(FocusState.Programmatic); }

    private void FindNext()
    {
        if (_buffer is null || string.IsNullOrEmpty(_find.Text)) return; var current = _editor.Document.Selection.EndPosition; var matches = EditorTextOperations.FindAll(_buffer.Text, _find.Text, matchCase: false); var match = matches.FirstOrDefault(m => m.Index >= current) ?? matches.FirstOrDefault(); if (match is null) return; _editor.Document.Selection.SetRange(match.Index, match.Index + match.Length); _editor.Document.Selection.ScrollIntoView(PointOptions.None);
    }

    private void ReplaceAll()
    {
        if (_buffer is null || string.IsNullOrEmpty(_find.Text)) return; var result = EditorTextOperations.ReplaceAll(_buffer.Text, _find.Text, _replace.Text ?? string.Empty, matchCase: false); if (result.Replacements == 0) return; _buffer = _services.Editor.UpdateText(_buffer, result.Text); SetDocumentText(result.Text); _ = HighlightAsync();
    }

    private async Task HighlightAsync()
    {
        if (_buffer is null || _buffer.Text.Length > 1_000_000) return;
        _highlightCts?.Cancel(); _highlightCts?.Dispose(); _highlightCts = new(); var token = _highlightCts.Token; var path = _buffer.Path; var text = _buffer.Text;
        try
        {
            await Task.Delay(90, token); var tokens = await Task.Run(() => SyntaxHighlighter.Tokenize(path, text, token), token); if (token.IsCancellationRequested || _disposed) return;
            _updatingDocument = true;
            try
            {
                var whole = _editor.Document.GetRange(0, Math.Max(0, text.Length)); whole.CharacterFormat.ForegroundColor = DefaultTextColor();
                foreach (var syntax in tokens)
                {
                    if (syntax.Start < 0 || syntax.Start + syntax.Length > text.Length) continue; var range = _editor.Document.GetRange(syntax.Start, syntax.Start + syntax.Length); range.CharacterFormat.ForegroundColor = TokenColor(syntax.Kind);
                }
            }
            finally { _updatingDocument = false; }
        }
        catch (OperationCanceledException) { }
    }

    private void SetDocumentText(string text)
    {
        _updatingDocument = true; try { _editor.Document.SetText(TextSetOptions.None, text); } finally { _updatingDocument = false; }
    }

    private string GetDocumentText()
    {
        _editor.Document.GetText(TextGetOptions.UseCrlf, out var text); if (text.EndsWith('\r')) text = text[..^1]; var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'); return _lineEnding == "\r\n" ? normalized.Replace("\n", "\r\n", StringComparison.Ordinal) : normalized;
    }

    private static string DetectLineEnding(string text) => text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
    private static Color DefaultTextColor() => Microsoft.UI.Colors.Gainsboro;
    private static Color TokenColor(SyntaxTokenKind kind) => kind switch { SyntaxTokenKind.Keyword => Microsoft.UI.Colors.DeepSkyBlue, SyntaxTokenKind.String => Microsoft.UI.Colors.LightSalmon, SyntaxTokenKind.Comment => Microsoft.UI.Colors.MediumSeaGreen, SyntaxTokenKind.Number => Microsoft.UI.Colors.Khaki, SyntaxTokenKind.Property => Microsoft.UI.Colors.LightSkyBlue, SyntaxTokenKind.Heading => Microsoft.UI.Colors.CornflowerBlue, SyntaxTokenKind.Tag => Microsoft.UI.Colors.DodgerBlue, _ => DefaultTextColor() };

    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _highlightCts?.Cancel(); _highlightCts?.Dispose(); if (_watcher is not null) { _watcher.Changed -= Watcher_Changed; _ = _watcher.DisposeAsync(); } GC.SuppressFinalize(this);
    }
}

internal static class DispatcherQueueExtensions
{
    public static Task EnqueueAsync(this Microsoft.UI.Dispatching.DispatcherQueue queue, Func<Task> action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); queue.TryEnqueue(async () => { try { await action(); completion.SetResult(); } catch (Exception ex) { completion.SetException(ex); } }); return completion.Task;
    }
}
