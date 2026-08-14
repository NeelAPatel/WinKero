using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WinKero.App.Dialogs;
using WinKero.App.Services;
using WinKero.Core.Diff;
using WinKero.Core.Editor;
using WinKero.Core.Models;

namespace WinKero.App.Controls;

public sealed class DiffViewerControl : UserControl, IDisposable
{
    private readonly AppServices _services;
    private readonly ProjectState _project;
    private DiffPaneDescriptor _descriptor;
    private readonly Action<string, string> _showError;
    private readonly Grid _host = new();
    private readonly TextBlock _summary = new() { FontSize = 11, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
    private CancellationTokenSource? _loadCts;
    private bool _loadedOnce;
    private bool _updatingModeControls;
    private bool _disposed;

    public DiffViewerControl(AppServices services, ProjectState project, DiffPaneDescriptor descriptor, Action<string, string> showError)
    {
        _services = services; _project = project; _descriptor = descriptor; _showError = showError; BuildUi();
        Loaded += async (_, _) =>
        {
            if (_loadedOnce) return;
            _loadedOnce = true;
            await LoadAsync();
        };
        // PaneWorkspaceControl owns disposal; Unloaded can be a temporary reparenting signal.
    }

    private void BuildUi()
    {
        var root = new Grid(); root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) }); root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var toolbar = new Grid { Padding = new Thickness(7, 3, 7, 3), Background = (Brush)Application.Current.Resources["WinKeroSidebarBrush"] }; toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var view = new ComboBox { MinWidth = 94, SelectedIndex = _descriptor.ViewMode == DiffViewMode.Unified ? 0 : 1, ItemsSource = new[] { "Unified", "Split" } };
        view.SelectionChanged += async (_, _) =>
        {
            if (_updatingModeControls) return;
            _descriptor = _descriptor with { ViewMode = view.SelectedIndex == 0 ? DiffViewMode.Unified : DiffViewMode.Split };
            // Unified/Split only affects review rendering. Rebuilding while Edit is active would
            // destroy a live editor buffer, so simply remember the preference until Review resumes.
            if (_descriptor.EditMode != DiffEditMode.Edit) await LoadAsync();
        };
        toolbar.Children.Add(view);

        var edit = new ComboBox { MinWidth = 90, Margin = new Thickness(6, 0, 0, 0), ItemsSource = new[] { "Review", "Edit" }, SelectedIndex = _descriptor.EditMode == DiffEditMode.Edit ? 1 : 0 };
        edit.IsEnabled = _descriptor.Source == DiffSourceKind.WorkingTree;
        edit.SelectionChanged += async (_, _) =>
        {
            if (_updatingModeControls) return;
            var next = edit.SelectedIndex == 1 ? DiffEditMode.Edit : DiffEditMode.Review;
            if (next == _descriptor.EditMode) return;

            if (_descriptor.EditMode == DiffEditMode.Edit && next == DiffEditMode.Review && HasUnsavedChanges)
            {
                var decision = await UnsavedChangesPrompt.ShowAsync(XamlRoot, DirtyDocumentPaths, "leaving Edit mode");
                var saved = decision != UnsavedCloseDecision.Save || await SaveAllDirtyEditorsAsync();
                if (!UnsavedClosePolicy.CanProceed(decision, saved))
                {
                    _updatingModeControls = true;
                    edit.SelectedIndex = 1;
                    _updatingModeControls = false;
                    return;
                }
            }

            _descriptor = _descriptor with { EditMode = next };
            await LoadAsync();
        };
        Grid.SetColumn(edit, 1); toolbar.Children.Add(edit); Grid.SetColumn(_summary, 3); toolbar.Children.Add(_summary); root.Children.Add(toolbar); Grid.SetRow(_host, 1); root.Children.Add(_host); Content = root;
    }

    public bool HasUnsavedChanges => DirtyEditors.Count > 0;
    public IReadOnlyList<string> DirtyDocumentPaths => DirtyEditors.Select(editor => editor.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public async Task<bool> SaveAllDirtyEditorsAsync()
    {
        var editors = DirtyEditors;
        foreach (var editor in editors)
            if (!await editor.SaveAsync()) return false;
        return true;
    }

    internal IReadOnlyList<CodeEditorControl> DirtyEditors => _host.Children.OfType<CodeEditorControl>().Where(editor => editor.IsDirty).ToArray();

    public void RetargetDescriptor(DiffPaneDescriptor descriptor)
    {
        _descriptor = descriptor;
        if (_descriptor.EditMode == DiffEditMode.Edit && _host.Children.OfType<CodeEditorControl>().FirstOrDefault() is { } editor)
        {
            var repo = _project.ResolvedDirectory ?? _project.PinnedDirectory;
            if (!string.IsNullOrWhiteSpace(repo))
            {
                var path = System.IO.Path.IsPathFullyQualified(_descriptor.Path) ? _descriptor.Path : System.IO.Path.Combine(repo, _descriptor.Path);
                editor.RetargetPath(path);
            }
            return;
        }
        if (_loadedOnce) _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_disposed) return;
        _loadCts?.Cancel(); _loadCts?.Dispose(); _loadCts = new(); var ct = _loadCts.Token; ClearHost(); _host.Children.Add(new ProgressRing { IsActive = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        try
        {
            var repo = _project.ResolvedDirectory ?? _project.PinnedDirectory ?? throw new InvalidOperationException("Project has no repository directory.");
            if (_descriptor.EditMode == DiffEditMode.Edit && _descriptor.Source == DiffSourceKind.WorkingTree)
            {
                var path = System.IO.Path.IsPathFullyQualified(_descriptor.Path) ? _descriptor.Path : System.IO.Path.Combine(repo, _descriptor.Path); ClearHost(); _host.Children.Add(new CodeEditorControl(_services, path, _showError)); _summary.Text = "Live working-tree edit"; return;
            }
            var raw = _descriptor.Source switch
            {
                DiffSourceKind.Staged => await _services.Git.GetDiffAsync(repo, staged: true, _descriptor.Path, ct),
                DiffSourceKind.Commit when !string.IsNullOrWhiteSpace(_descriptor.Commit) => await _services.Git.GetCommitDiffAsync(repo, _descriptor.Commit, ct),
                _ => await _services.Git.GetDiffAsync(repo, staged: false, _descriptor.Path, ct)
            };
            var document = await Task.Run(() => UnifiedDiffParser.Parse(raw), ct);
            ClearHost();
            if (_descriptor.Source == DiffSourceKind.Commit && string.IsNullOrWhiteSpace(_descriptor.Path))
            {
                var allLines = new List<DiffDisplayLine>();
                foreach (var file in document.Files)
                {
                    allLines.Add(new DiffDisplayLine(DiffLineKind.Context, $"diff — {file.OldPath} → {file.NewPath}", null, null, true));
                    if (file.IsBinary) { allLines.Add(new DiffDisplayLine(DiffLineKind.Context, "Binary file", null, null, true)); continue; }
                    allLines.AddRange(file.Hunks.SelectMany(h => new[] { new DiffDisplayLine(DiffLineKind.Context, h.Header, null, null, true) }.Concat(h.Lines.Select(l => new DiffDisplayLine(l.Kind, l.Text, l.OldLineNumber, l.NewLineNumber, false)))));
                }
                if (allLines.Count == 0) { _host.Children.Add(Centered("No changes in this commit.")); _summary.Text = "No changes"; return; }
                var allAdded = allLines.Count(l => l.Kind == DiffLineKind.Added); var allRemoved = allLines.Count(l => l.Kind == DiffLineKind.Removed); _summary.Text = $"{document.Files.Count} files · +{allAdded}  −{allRemoved}";
                _host.Children.Add(_descriptor.ViewMode == DiffViewMode.Unified ? BuildUnified(allLines) : BuildSplit(allLines));
                return;
            }
            var target = document.Files.FirstOrDefault(f => string.Equals(f.NewPath, Normalize(_descriptor.Path), StringComparison.OrdinalIgnoreCase) || string.Equals(f.OldPath, Normalize(_descriptor.Path), StringComparison.OrdinalIgnoreCase)) ?? document.Files.FirstOrDefault();
            if (target is null) { _host.Children.Add(Centered("No diff for this file.")); _summary.Text = "No changes"; return; }
            if (target.IsBinary) { _host.Children.Add(Centered("Binary file — textual diff is unavailable.")); _summary.Text = "Binary"; return; }
            var lines = target.Hunks.SelectMany(h => new[] { new DiffDisplayLine(DiffLineKind.Context, h.Header, null, null, true) }.Concat(h.Lines.Select(l => new DiffDisplayLine(l.Kind, l.Text, l.OldLineNumber, l.NewLineNumber, false)))).ToArray();
            var added = lines.Count(l => l.Kind == DiffLineKind.Added); var removed = lines.Count(l => l.Kind == DiffLineKind.Removed); _summary.Text = $"+{added}  −{removed}";
            _host.Children.Add(_descriptor.ViewMode == DiffViewMode.Unified ? BuildUnified(lines) : BuildSplit(lines));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ClearHost(); _host.Children.Add(Centered("Diff could not be loaded.")); _showError("Could not load diff", ex.Message); }
    }

    private void ClearHost()
    {
        foreach (var disposable in _host.Children.OfType<IDisposable>().ToArray()) disposable.Dispose();
        _host.Children.Clear();
    }

    private FrameworkElement BuildUnified(IReadOnlyList<DiffDisplayLine> lines)
    {
        var list = CreateDiffList(lines);
        list.Padding = new Thickness(0);
        list.ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Grid Padding='6,1'><Grid.ColumnDefinitions><ColumnDefinition Width='42'/><ColumnDefinition Width='42'/><ColumnDefinition Width='18'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions><TextBlock Text='{Binding OldNumber}' Opacity='.45'/><TextBlock Grid.Column='1' Text='{Binding NewNumber}' Opacity='.45'/><TextBlock Grid.Column='2' Text='{Binding Prefix}'/><TextBlock Grid.Column='3' Text='{Binding Text}' TextWrapping='NoWrap'/></Grid></DataTemplate>");
        return list;
    }

    private FrameworkElement BuildSplit(IReadOnlyList<DiffDisplayLine> lines)
    {
        var rows = BuildSplitRows(lines); var list = CreateDiffList(rows);
        list.ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Grid Padding='4,1' ColumnSpacing='8'><Grid.ColumnDefinitions><ColumnDefinition Width='32'/><ColumnDefinition Width='*'/><ColumnDefinition Width='32'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions><TextBlock Text='{Binding OldNumber}' Opacity='.45'/><TextBlock Grid.Column='1' Text='{Binding OldText}'/><TextBlock Grid.Column='2' Text='{Binding NewNumber}' Opacity='.45'/><TextBlock Grid.Column='3' Text='{Binding NewText}'/></Grid></DataTemplate>"); return list;
    }

    private ListView CreateDiffList(object itemsSource)
    {
        var list = new ListView { ItemsSource = itemsSource, SelectionMode = ListViewSelectionMode.None, IsTabStop = false };
        ApplyTypography(list);
        return list;
    }

    private void ApplyTypography(Control control)
    {
        control.FontFamily = new FontFamily(_services.Settings.FontFamily);
        control.FontSize = Math.Clamp(_services.Settings.FontSize, 8, 32);
        control.FontWeight = _services.Settings.FontWeight switch
        {
            FontWeightChoice.Light => Microsoft.UI.Text.FontWeights.Light,
            FontWeightChoice.Medium => Microsoft.UI.Text.FontWeights.Medium,
            FontWeightChoice.SemiBold => Microsoft.UI.Text.FontWeights.SemiBold,
            FontWeightChoice.Bold => Microsoft.UI.Text.FontWeights.Bold,
            _ => Microsoft.UI.Text.FontWeights.Normal
        };
    }

    public void ApplySettings()
    {
        foreach (var control in _host.Children.OfType<Control>()) ApplyTypography(control);
        foreach (var editor in _host.Children.OfType<CodeEditorControl>()) editor.ApplySettings(_services.Settings);
    }

    private static IReadOnlyList<SplitDiffRow> BuildSplitRows(IReadOnlyList<DiffDisplayLine> lines)
    {
        var result = new List<SplitDiffRow>(); var removed = new Queue<DiffDisplayLine>(); var added = new Queue<DiffDisplayLine>();
        void Flush() { while (removed.Count > 0 || added.Count > 0) { var l = removed.Count > 0 ? removed.Dequeue() : null; var r = added.Count > 0 ? added.Dequeue() : null; result.Add(new(l?.OldLineNumber, l?.Text, r?.NewLineNumber, r?.Text)); } }
        foreach (var line in lines)
        {
            if (line.IsHeader) { Flush(); result.Add(new(null, line.Text, null, line.Text)); continue; }
            if (line.Kind == DiffLineKind.Removed) { removed.Enqueue(line); continue; }
            if (line.Kind == DiffLineKind.Added) { added.Enqueue(line); continue; }
            Flush(); result.Add(new(line.OldLineNumber, line.Text, line.NewLineNumber, line.Text));
        }
        Flush(); return result;
    }

    private static TextBlock Centered(string text) => new() { Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.65, TextWrapping = TextWrapping.Wrap };
    private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('.', '/');

    public void Dispose() { if (_disposed) return; _disposed = true; _loadCts?.Cancel(); _loadCts?.Dispose(); ClearHost(); GC.SuppressFinalize(this); }

    private sealed record DiffDisplayLine(DiffLineKind Kind, string Text, int? OldLineNumber, int? NewLineNumber, bool IsHeader)
    {
        public string OldNumber => OldLineNumber?.ToString() ?? string.Empty; public string NewNumber => NewLineNumber?.ToString() ?? string.Empty; public string Prefix => IsHeader ? "" : Kind switch { DiffLineKind.Added => "+", DiffLineKind.Removed => "−", _ => " " };
    }
    private sealed record SplitDiffRow(int? OldLine, string? OldText, int? NewLine, string? NewText) { public string OldNumber => OldLine?.ToString() ?? string.Empty; public string NewNumber => NewLine?.ToString() ?? string.Empty; }
}
