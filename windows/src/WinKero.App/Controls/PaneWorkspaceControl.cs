using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WinKero.App.Dialogs;
using WinKero.App.DesignSystem;
using WinKero.App.Services;
using WinKero.Core.Editor;
using WinKero.Core.Models;
using WinKero.Core.Panes;
using WinKero.Core.Services;
using WinKero.Terminal.Native;
using WinKero.Terminal.Native.Elevation;
using Windows.Foundation;
using Windows.ApplicationModel.DataTransfer;
using WinKero.Core.Terminal;

namespace WinKero.App.Controls;

public sealed class PaneWorkspaceControl : UserControl, IDisposable
{
    private readonly AppServices _services;
    private ProjectState _project;
    private SessionState _session;
    private readonly Action<SessionState> _updated;
    private readonly Action<string, string> _showError;
    private readonly Dictionary<Guid, ITerminalRuntime> _terminals = [];
    private readonly Dictionary<Guid, FrameworkElement> _paneBodies = [];
    private bool _disposed;

    public PaneWorkspaceControl(AppServices services, ProjectState project, SessionState session, Action<SessionState> updated, Action<string, string> showError)
    {
        _services = services; _project = project; _session = session; _updated = updated; _showError = showError;
        HorizontalContentAlignment = HorizontalAlignment.Stretch; VerticalContentAlignment = VerticalAlignment.Stretch;
        Render();
    }

    public void UpdateProject(ProjectState project)
    {
        if (project.Id != _project.Id) throw new ArgumentException("Cannot retarget a pane workspace to a different project.", nameof(project));
        _project = project;
    }

    public void ApplySessionStateAfterPathRename(SessionState session)
    {
        if (session.Id != _session.Id) throw new ArgumentException("Cannot retarget a pane workspace to a different session.", nameof(session));
        _session = session;
        foreach (var leaf in PaneLayoutService.EnumerateLeaves(session.PaneTree))
        {
            if (!_paneBodies.TryGetValue(leaf.Id, out var body)) continue;
            switch (body, leaf.Content)
            {
                case (CodeEditorControl editor, FilePaneDescriptor file): editor.RetargetPath(file.Path); break;
                case (DiffViewerControl diff, DiffPaneDescriptor descriptor): diff.RetargetDescriptor(descriptor); break;
            }
        }
        Render();
    }

    public int? FocusedTerminalProcessId => _session.FocusedPaneId is { } id && _terminals.TryGetValue(id, out var runtime) ? runtime.ProcessId : null;
    public string? FocusedTerminalCurrentDirectory => _session.FocusedPaneId is { } id && _terminals.TryGetValue(id, out var runtime) ? runtime.CurrentDirectory : _session.LastKnownWorkingDirectory;
    public string? FocusedTerminalDisplayTitle => _session.FocusedPaneId is { } id && _terminals.TryGetValue(id, out var runtime)
        ? (runtime.IsElevated ? "🛡 " : string.Empty) + runtime.Profile.DisplayName + (runtime.IsElevated ? " — Administrator" : string.Empty)
        : null;

    public Guid? FocusedPaneId => _session.FocusedPaneId;
    public bool HasUnsavedChanges => DirtyEditors.Count > 0;
    public IReadOnlyList<string> DirtyDocumentPaths => DirtyEditors.Select(editor => editor.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public void ApplySettings()
    {
        var themeId = EffectiveTerminalThemeId();
        foreach (var runtime in _terminals.Values) runtime.ApplyAppearance(_services.Settings, themeId);
        foreach (var body in _paneBodies.Values)
        {
            if (body is CodeEditorControl editor) editor.ApplySettings(_services.Settings);
            else if (body is DiffViewerControl diff) diff.ApplySettings();
        }

        // Pane bodies are cached; re-rendering only rebuilds native chrome around them.
        Render();
    }

    public void FocusPane(PaneNavigationDirection direction)
    {
        if (_session.FocusedPaneId is not { } current) return;
        var target = PaneLayoutService.FindAdjacentLeaf(_session.PaneTree, current, direction);
        if (target is null) return;
        _session = _session with { FocusedPaneId = target };
        CommitAndRender();
    }

    public void FocusNextPane(bool reverse = false)
    {
        var leaves = PaneLayoutService.EnumerateLeaves(_session.PaneTree);
        if (leaves.Count < 2) return;
        var index = _session.FocusedPaneId is { } id ? leaves.ToList().FindIndex(x => x.Id == id) : -1;
        var next = reverse ? (index <= 0 ? leaves.Count - 1 : index - 1) : (index + 1) % leaves.Count;
        _session = _session with { FocusedPaneId = leaves[next].Id };
        CommitAndRender();
    }

    public void ResizeFocusedPane(PaneNavigationDirection direction, double delta = 0.05)
    {
        if (_session.FocusedPaneId is not { } id) return;
        var next = PaneLayoutService.ResizeToward(_session.PaneTree, id, direction, delta);
        if (ReferenceEquals(next, _session.PaneTree) || next == _session.PaneTree) return;
        _session = _session with { PaneTree = next };
        CommitAndRender();
    }

    public void SplitFocusedWithSameProfile(PaneSplitDirection direction)
    {
        if (_session.FocusedPaneId is not { } id || PaneLayoutService.Find(_session.PaneTree, id) is not ContentPaneNode { Content: TerminalPaneDescriptor terminal }) return;
        SplitTerminal(id, direction, terminal.ProfileId, terminal.IsElevated);
    }

    public async Task CloseFocusedPaneAsync()
    {
        if (_session.FocusedPaneId is { } id) await ClosePaneAsync(id);
    }

    public async Task<bool> SaveAllDirtyEditorsAsync()
    {
        foreach (var editor in DirtyEditors)
            if (!await editor.SaveAsync()) return false;
        return true;
    }

    public void InsertPaneSubtree(PaneNode subtree, PaneSplitDirection direction)
    {
        ArgumentNullException.ThrowIfNull(subtree);
        if (_session.FocusedPaneId is not { } target) return;
        _session = _session with { PaneTree = PaneLayoutService.SplitNode(_session.PaneTree, target, direction, subtree), FocusedPaneId = PaneLayoutService.EnumerateLeaves(subtree).FirstOrDefault()?.Id ?? target, ZoomedPaneId = null };
        CommitAndRender();
    }

    public void OpenFileToSide(string path)
    {
        if (_session.FocusedPaneId is not { } target) return;
        var pane = new ContentPaneNode(Guid.NewGuid(), new FilePaneDescriptor(Path.GetFullPath(path)));
        _session = _session with { PaneTree = PaneLayoutService.Split(_session.PaneTree, target, PaneSplitDirection.Right, pane), FocusedPaneId = pane.Id };
        CommitAndRender();
    }

    public void SplitFocusedTerminal(PaneSplitDirection direction, string profileId, bool elevated = false)
    {
        if (_session.FocusedPaneId is { } target) SplitTerminal(target, direction, profileId, elevated);
    }

    public void EqualizePanes()
    {
        _session = _session with { PaneTree = PaneLayoutService.Equalize(_session.PaneTree) }; CommitAndRender();
    }

    public void ToggleFocusedPaneZoom()
    {
        if (_session.FocusedPaneId is not { } id) return; _session = _session with { ZoomedPaneId = _session.ZoomedPaneId == id ? null : id }; CommitAndRender();
    }

    public async Task ChangeDirectoryInFocusedTerminalAsync(string directory)
    {
        if (_session.FocusedPaneId is not { } id || !_terminals.TryGetValue(id, out var runtime)) return;
        var full = Path.GetFullPath(directory);
        string target = full;
        if (runtime.Profile.Source == ShellProfileSource.Wsl)
            target = await ShellWorkingDirectoryTranslator.TryToWslAsync(full, runtime.Profile.WslDistributionName) ?? full;
        else if (string.Equals(runtime.Profile.Id, ShellProfileService.GitBashId, StringComparison.OrdinalIgnoreCase))
            target = ShellWorkingDirectoryTranslator.ToGitBash(full);

        string command;
        var exe = Path.GetFileName(runtime.Profile.ExecutablePath);
        if (runtime.Profile.Source == ShellProfileSource.Wsl || string.Equals(runtime.Profile.Id, ShellProfileService.GitBashId, StringComparison.OrdinalIgnoreCase) || exe.Equals("bash.exe", StringComparison.OrdinalIgnoreCase))
            command = $"cd -- '{target.Replace("'", "'\"'\"'", StringComparison.Ordinal)}'\r";
        else if (exe.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase))
            command = $"cd /d \"{target.Replace("\"", "\"\"", StringComparison.Ordinal)}\"\r";
        else
            command = $"Set-Location -LiteralPath '{target.Replace("'", "''", StringComparison.Ordinal)}'\r";
        runtime.WriteInput(command);
    }

    public void CopyFocusedTerminalSelection()
    {
        if (_session.FocusedPaneId is not { } id || !_terminals.TryGetValue(id, out var runtime)) return;
        var selected = runtime.TakeSelectedText();
        if (string.IsNullOrEmpty(selected)) return;
        var package = new DataPackage();
        package.SetText(selected);
        Clipboard.SetContent(package);
    }

    public async Task PasteIntoFocusedTerminalAsync()
    {
        if (_session.FocusedPaneId is not { } id || !_terminals.TryGetValue(id, out var runtime)) return;
        string text;
        try
        {
            var view = Clipboard.GetContent();
            if (!view.Contains(StandardDataFormats.Text)) return;
            text = await view.GetTextAsync();
        }
        catch (Exception ex) { _showError("Could not read clipboard", ex.Message); return; }
        if (string.IsNullOrEmpty(text)) return;

        var multiline = text.Contains('\r') || text.Contains('\n');
        if (multiline || text.Length > 4096)
        {
            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').Length;
            var preview = text.Length > 800 ? text[..800] + "…" : text;
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = multiline ? $"Paste {lines} lines into terminal?" : $"Paste {text.Length:N0} characters into terminal?",
                Content = new TextBox { Text = preview, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 260 },
                PrimaryButtonText = "Paste",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        }
        runtime.WriteInput(text);
    }

    public async Task ShowTerminalSearchAsync()
    {
        if (_session.FocusedPaneId is not { } id || !_terminals.TryGetValue(id, out var runtime)) return;
        var query = new TextBox { PlaceholderText = "Search terminal output", MinWidth = 460 };
        var results = new ListView { MinHeight = 260, MaxHeight = 420, SelectionMode = ListViewSelectionMode.None, IsTabStop = false };
        var count = new TextBlock { Opacity = 0.62 };
        WinKeroUi.ApplyTextRole(count, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 11);
        void Refresh()
        {
            var matches = runtime.SearchOutput(query.Text, 200);
            results.ItemsSource = matches.Select(match => $"{match.LineNumber,6}  {match.Text}").ToArray();
            count.Text = string.IsNullOrWhiteSpace(query.Text) ? "Type to search the current terminal output buffer." : $"{matches.Count:N0} matching lines (newest first)";
        }
        query.TextChanged += (_, _) => Refresh();
        var panel = new StackPanel { Spacing = 8, Children = { query, count, results } };
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Find in Terminal", Content = panel, CloseButtonText = "Close" };
        dialog.Opened += (_, _) => query.Focus(FocusState.Programmatic);
        Refresh();
        await dialog.ShowAsync();
    }

    private void Render()
    {
        var activeIds = PaneLayoutService.EnumerateLeaves(_session.PaneTree).Select(x => x.Id).ToHashSet();
        foreach (var stale in _terminals.Keys.Where(id => !activeIds.Contains(id)).ToArray())
        {
            _terminals[stale].Dispose();
            _terminals.Remove(stale);
        }
        foreach (var stale in _paneBodies.Keys.Where(id => !activeIds.Contains(id)).ToArray()) DisposePane(stale);

        // Cached pane bodies are still children of the old detached Grid even after Content is cleared.
        // Explicitly remove them from their immediate parent before adding them to the rebuilt layout; otherwise
        // WinUI rejects the reparent with "Element is already the child of another element."
        DetachCachedPaneBodies();
        Content = null;
        Content = _session.ZoomedPaneId is { } zoomId && PaneLayoutService.Find(_session.PaneTree, zoomId) is ContentPaneNode zoom
            ? BuildLeaf(zoom)
            : BuildNode(_session.PaneTree);
    }

    private void DetachCachedPaneBodies()
    {
        foreach (var body in _paneBodies.Values)
        {
            if (body.Parent is Panel panel) panel.Children.Remove(body);
            else if (body.Parent is Border border && ReferenceEquals(border.Child, body)) border.Child = null;
            else if (body.Parent is ContentControl content && ReferenceEquals(content.Content, body)) content.Content = null;
        }
    }

    private FrameworkElement BuildNode(PaneNode node)
    {
        if (node is ContentPaneNode leaf) return BuildLeaf(leaf);
        var split = (SplitPaneNode)node;
        var grid = new Grid { Background = (Brush)Application.Current.Resources["WinKeroTerminalBrush"] };
        var divider = new Border { Background = (Brush)Application.Current.Resources["WinKeroBorderBrush"] };
        var dividerThickness = WinKeroUi.EffectivePaneSplitterThickness(_services.Settings);
        if (split.Orientation == SplitOrientation.Horizontal)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(split.Ratio, GridUnitType.Star), MinWidth = WinKeroUi.PaneMinimumWidth });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(dividerThickness) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - split.Ratio, GridUnitType.Star), MinWidth = WinKeroUi.PaneMinimumWidth });
            var first = BuildNode(split.First); var second = BuildNode(split.Second); Grid.SetColumn(first, 0); Grid.SetColumn(divider, 1); Grid.SetColumn(second, 2); grid.Children.Add(first); grid.Children.Add(divider); grid.Children.Add(second);
        }
        else
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(split.Ratio, GridUnitType.Star), MinHeight = WinKeroUi.PaneMinimumHeight });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(dividerThickness) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - split.Ratio, GridUnitType.Star), MinHeight = WinKeroUi.PaneMinimumHeight });
            var first = BuildNode(split.First); var second = BuildNode(split.Second); Grid.SetRow(first, 0); Grid.SetRow(divider, 1); Grid.SetRow(second, 2); grid.Children.Add(first); grid.Children.Add(divider); grid.Children.Add(second);
        }
        WireDivider(divider, grid, split);
        return grid;
    }

    private void WireDivider(Border divider, Grid grid, SplitPaneNode split)
    {
        bool dragging = false; Point start = default; double ratio = split.Ratio;
        var dividerThickness = WinKeroUi.EffectivePaneSplitterThickness(_services.Settings);
        divider.PointerPressed += (_, e) => { dragging = true; start = e.GetCurrentPoint(grid).Position; divider.CapturePointer(e.Pointer); e.Handled = true; };
        divider.PointerMoved += (_, e) =>
        {
            if (!dragging) return; var now = e.GetCurrentPoint(grid).Position;
            var delta = split.Orientation == SplitOrientation.Horizontal ? now.X - start.X : now.Y - start.Y;
            var total = split.Orientation == SplitOrientation.Horizontal ? Math.Max(1, grid.ActualWidth - dividerThickness) : Math.Max(1, grid.ActualHeight - dividerThickness);
            var next = Math.Clamp(ratio + delta / total, PaneLayoutService.MinimumRatio, PaneLayoutService.MaximumRatio);
            if (split.Orientation == SplitOrientation.Horizontal) { grid.ColumnDefinitions[0].Width = new GridLength(next, GridUnitType.Star); grid.ColumnDefinitions[2].Width = new GridLength(1 - next, GridUnitType.Star); }
            else { grid.RowDefinitions[0].Height = new GridLength(next, GridUnitType.Star); grid.RowDefinitions[2].Height = new GridLength(1 - next, GridUnitType.Star); }
            e.Handled = true;
        };
        divider.PointerReleased += (_, e) =>
        {
            if (!dragging) return; dragging = false; divider.ReleasePointerCapture(e.Pointer); var now = e.GetCurrentPoint(grid).Position;
            var delta = split.Orientation == SplitOrientation.Horizontal ? now.X - start.X : now.Y - start.Y; var total = split.Orientation == SplitOrientation.Horizontal ? Math.Max(1, grid.ActualWidth - dividerThickness) : Math.Max(1, grid.ActualHeight - dividerThickness);
            var next = Math.Clamp(ratio + delta / total, PaneLayoutService.MinimumRatio, PaneLayoutService.MaximumRatio); _session = _session with { PaneTree = PaneLayoutService.SetRatio(_session.PaneTree, split.Id, next) }; Commit(); e.Handled = true;
        };
    }

    private FrameworkElement BuildLeaf(ContentPaneNode leaf)
    {
        var border = new Border
        {
            BorderThickness = new Thickness(_session.FocusedPaneId == leaf.Id ? 1 : 0),
            BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.DodgerBlue),
            Background = (Brush)Application.Current.Resources["WinKeroTerminalBrush"]
        };
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = WinKeroUi.IsLegacy(_services.Settings) ? new GridLength(30) : GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var header = BuildPaneHeader(leaf); var body = BuildPaneBody(leaf); Grid.SetRow(body, 1); grid.Children.Add(header); grid.Children.Add(body); border.Child = grid;
        border.PointerPressed += (_, _) => { if (_session.FocusedPaneId != leaf.Id) { _session = _session with { FocusedPaneId = leaf.Id }; CommitAndRender(); } };
        return border;
    }

    private FrameworkElement BuildPaneHeader(ContentPaneNode leaf)
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        var grid = new Grid
        {
            Background = (Brush)Application.Current.Resources["WinKeroSidebarBrush"],
            Padding = legacy ? new Thickness(7, 0, 3, 0) : new Thickness(WinKeroUi.SpaceS, WinKeroUi.SpaceXs, WinKeroUi.SpaceXs, WinKeroUi.SpaceXs)
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock
        {
            Text = PaneTitle(leaf),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        WinKeroUi.ApplyTextRole(title, _services.Settings, WinKeroTextRole.Body, legacyFontSize: 11);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = legacy ? 0 : WinKeroUi.SpaceXs
        };

        var splitIcon = new FontIcon { Glyph = "\uE90E" };
        var moreIcon = new FontIcon { Glyph = "\uE712" };
        if (legacy)
        {
            splitIcon.FontSize = 10;
            moreIcon.FontSize = 11;
        }

        var split = new DropDownButton { Content = splitIcon, Flyout = BuildSplitMenu(leaf) };
        var more = new DropDownButton { Content = moreIcon, Flyout = BuildPaneMenu(leaf) };
        WinKeroUi.ConfigureDropDownButton(split, _services.Settings, 28, 26, new Thickness(7, 3, 7, 3));
        WinKeroUi.ConfigureDropDownButton(more, _services.Settings, 28, 26, new Thickness(7, 3, 7, 3));
        ToolTipService.SetToolTip(split, "Split pane");
        ToolTipService.SetToolTip(more, "Pane actions");

        actions.Children.Add(split);
        actions.Children.Add(more);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(title);
        grid.Children.Add(actions);
        return grid;
    }

    private FlyoutBase BuildSplitMenu(ContentPaneNode leaf)
    {
        var flyout = new MenuFlyout();
        foreach (var direction in new[] { PaneSplitDirection.Right, PaneSplitDirection.Down, PaneSplitDirection.Left, PaneSplitDirection.Up })
        {
            var sub = new MenuFlyoutSubItem { Text = $"Split {direction}" };
            if (leaf.Content is TerminalPaneDescriptor terminal)
            {
                var same = new MenuFlyoutItem { Text = "Same Profile" }; same.Click += (_, _) => SplitTerminal(leaf.Id, direction, terminal.ProfileId, terminal.IsElevated); sub.Items.Add(same); sub.Items.Add(new MenuFlyoutSeparator());
            }
            AddSplitProfileGroup(sub, _services.ShellProfiles.VisibleProfiles.Where(p => p.Source is ShellProfileSource.BuiltIn or ShellProfileSource.Detected), null, leaf.Id, direction);
            AddSplitProfileGroup(sub, _services.ShellProfiles.VisibleProfiles.Where(p => p.Source == ShellProfileSource.Wsl), "WSL", leaf.Id, direction);
            AddSplitProfileGroup(sub, _services.ShellProfiles.VisibleProfiles.Where(p => p.Source == ShellProfileSource.Developer), "Developer", leaf.Id, direction);
            AddSplitProfileGroup(sub, _services.ShellProfiles.VisibleProfiles.Where(p => p.Source == ShellProfileSource.Custom), "Custom", leaf.Id, direction);
            var adminProfiles = _services.ShellProfiles.VisibleProfiles.Where(p => p.SupportsElevation).ToArray();
            if (adminProfiles.Length > 0)
            {
                var admin = new MenuFlyoutSubItem { Text = "Administrator" };
                foreach (var profile in adminProfiles) { var item = new MenuFlyoutItem { Text = profile.DisplayName }; item.Click += (_, _) => SplitTerminal(leaf.Id, direction, profile.Id, true); admin.Items.Add(item); }
                sub.Items.Add(new MenuFlyoutSeparator()); sub.Items.Add(admin);
            }
            flyout.Items.Add(sub);
        }
        return flyout;
    }

    private void AddSplitProfileGroup(MenuFlyoutSubItem parent, IEnumerable<ShellProfile> profiles, string? group, Guid paneId, PaneSplitDirection direction)
    {
        var items = profiles.ToArray();
        if (items.Length == 0) return;
        if (group is null)
        {
            foreach (var profile in items)
            {
                var item = new MenuFlyoutItem { Text = profile.DisplayName };
                item.Click += (_, _) => SplitTerminal(paneId, direction, profile.Id, false);
                parent.Items.Add(item);
            }
            return;
        }

        var subgroup = new MenuFlyoutSubItem { Text = group };
        foreach (var profile in items)
        {
            var item = new MenuFlyoutItem { Text = profile.DisplayName };
            item.Click += (_, _) => SplitTerminal(paneId, direction, profile.Id, false);
            subgroup.Items.Add(item);
        }
        parent.Items.Add(subgroup);
    }

    private FlyoutBase BuildPaneMenu(ContentPaneNode leaf)
    {
        var flyout = new MenuFlyout();
        var zoom = new MenuFlyoutItem { Text = _session.ZoomedPaneId == leaf.Id ? "Exit Pane Zoom" : "Zoom Pane" }; zoom.Click += (_, _) => { _session = _session with { ZoomedPaneId = _session.ZoomedPaneId == leaf.Id ? null : leaf.Id, FocusedPaneId = leaf.Id }; CommitAndRender(); }; flyout.Items.Add(zoom);
        var equalize = new MenuFlyoutItem { Text = "Equalize Panes" }; equalize.Click += (_, _) => { _session = _session with { PaneTree = PaneLayoutService.Equalize(_session.PaneTree) }; CommitAndRender(); }; flyout.Items.Add(equalize);
        if (leaf.Content is TerminalPaneDescriptor)
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
            var copy = new MenuFlyoutItem { Text = "Copy Selection" }; copy.Click += (_, _) => { _session = _session with { FocusedPaneId = leaf.Id }; CopyFocusedTerminalSelection(); }; flyout.Items.Add(copy);
            var paste = new MenuFlyoutItem { Text = "Paste" }; paste.Click += async (_, _) => { _session = _session with { FocusedPaneId = leaf.Id }; await PasteIntoFocusedTerminalAsync(); }; flyout.Items.Add(paste);
            var find = new MenuFlyoutItem { Text = "Find in Terminal…" }; find.Click += async (_, _) => { _session = _session with { FocusedPaneId = leaf.Id }; await ShowTerminalSearchAsync(); }; flyout.Items.Add(find);
        }
        flyout.Items.Add(new MenuFlyoutSeparator());
        var close = new MenuFlyoutItem { Text = "Close Pane", Icon = new SymbolIcon(Symbol.Cancel) }; close.Click += async (_, _) => await ClosePaneAsync(leaf.Id); flyout.Items.Add(close);
        return flyout;
    }

    private FrameworkElement BuildPaneBody(ContentPaneNode leaf)
    {
        if (_paneBodies.TryGetValue(leaf.Id, out var existing)) return existing;
        FrameworkElement body = leaf.Content switch
        {
            TerminalPaneDescriptor terminal => BuildTerminal(leaf.Id, terminal),
            FilePaneDescriptor file => new CodeEditorControl(_services, file.Path, _showError),
            DiffPaneDescriptor diff => new DiffViewerControl(_services, _project, diff, _showError),
            _ => new TextBlock { Text = "Unsupported pane", VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
        };
        _paneBodies[leaf.Id] = body;
        return body;
    }

    private FrameworkElement BuildTerminal(Guid paneId, TerminalPaneDescriptor descriptor)
    {
        var profile = _services.ShellProfiles.AllProfiles.FirstOrDefault(p => p.Id == descriptor.ProfileId) ?? _services.ShellProfiles.DefaultProfile;
        var working = descriptor.WorkingDirectory ?? _session.LastKnownWorkingDirectory ?? _project.ResolvedDirectory ?? _project.PinnedDirectory;
        if (!descriptor.IsElevated)
        {
            try
            {
                var request = new TerminalLaunchRequest(
                    profile, ShellLaunchMode.Normal, working, _services.Settings.CursorShape, _services.Settings.BlinkCursor,
                    RestoreHistory: _services.Settings.RestoreSessionHistory,
                    HistoryFilePath: Path.Combine(_services.HistoryRoot, $"{paneId:N}.txt"),
                    MaxHistoryLines: _services.Settings.MaxHistoryLinesPerTerminal,
                    ThemeId: EffectiveTerminalThemeId(),
                    FontFamily: _services.Settings.FontFamily,
                    FontSize: _services.Settings.FontSize,
                    LogOutput: false,
                    ProcessHostPath: _services.ProcessHostPath,
                    LaunchDescriptorDirectory: _services.LaunchRoot);
                var host = new TerminalHostControl(request); var runtime = new NormalRuntime(host, profile); _terminals[paneId] = runtime;
                host.TitleChanged += (_, title) => UpdateTerminalMetadata(paneId, title, host.CurrentDirectory); host.CurrentDirectoryChanged += (_, cwd) => UpdateTerminalMetadata(paneId, host.CurrentTitle, cwd); return host;
            }
            catch (Exception ex) { return BuildTerminalError(paneId, descriptor, ex.Message); }
        }

        var container = new Grid(); var progress = new ProgressRing { IsActive = true, Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; container.Children.Add(progress);
        container.Loaded += async (_, _) =>
        {
            try
            {
                var broker = new ElevationBroker();
                var launchRequest = new TerminalLaunchRequest(profile, ShellLaunchMode.Administrator, working, _services.Settings.CursorShape, _services.Settings.BlinkCursor);
                var connection = await broker.CreateConnectionAsync(_services.ElevatedHostPath, ElevatedLaunchPayload.From(launchRequest, 120, 40));
                if (_disposed || PaneLayoutService.Find(_session.PaneTree, paneId) is not ContentPaneNode) { connection.Dispose(); return; }
                var host = new ElevatedTerminalHostControl(
                    connection, _services.Settings.CursorShape, _services.Settings.BlinkCursor, EffectiveTerminalThemeId(),
                    _services.Settings.FontFamily, _services.Settings.FontSize, _services.Settings.RestoreSessionHistory,
                    Path.Combine(_services.HistoryRoot, $"{paneId:N}.txt"), _services.Settings.MaxHistoryLinesPerTerminal); _terminals[paneId] = new ElevatedRuntime(host, connection, profile, working);
                host.TitleChanged += (_, title) => UpdateTerminalMetadata(paneId, title, working); host.CurrentDirectoryChanged += (_, cwd) => UpdateTerminalMetadata(paneId, null, cwd); container.Children.Clear(); container.Children.Add(host);
            }
            catch (OperationCanceledException) { container.Children.Clear(); container.Children.Add(BuildTerminalError(paneId, descriptor, "Administrator launch was cancelled.")); }
            catch (Exception ex) { container.Children.Clear(); container.Children.Add(BuildTerminalError(paneId, descriptor, ex.Message)); }
        };
        return container;
    }

    private FrameworkElement BuildTerminalError(Guid paneId, TerminalPaneDescriptor descriptor, string message)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 8, MaxWidth = 480 };
        panel.Children.Add(new TextBlock { Text = "Terminal could not start", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextAlignment = TextAlignment.Center }); panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, TextAlignment = TextAlignment.Center });
        var retry = new Button { Content = "Retry", HorizontalAlignment = HorizontalAlignment.Center }; retry.Click += (_, _) => CommitAndRender(); panel.Children.Add(retry); return panel;
    }

    private void SplitTerminal(Guid targetId, PaneSplitDirection direction, string profileId, bool elevated)
    {
        var targetRuntime = _terminals.GetValueOrDefault(targetId); var cwd = targetRuntime?.CurrentDirectory ?? _session.LastKnownWorkingDirectory ?? _project.ResolvedDirectory;
        var pane = new ContentPaneNode(Guid.NewGuid(), new TerminalPaneDescriptor(profileId, cwd, elevated, _services.Settings.RestoreSessionHistory));
        _session = _session with { PaneTree = PaneLayoutService.Split(_session.PaneTree, targetId, direction, pane), FocusedPaneId = pane.Id, ZoomedPaneId = null }; CommitAndRender();
    }

    private async Task ClosePaneAsync(Guid paneId)
    {
        var next = PaneLayoutService.Close(_session.PaneTree, paneId);
        if (next is null) { _showError("Cannot close final pane", "Close the session tab instead, or create another pane first."); return; }
        var dirty = DirtyEditorsForPane(paneId);
        if (dirty.Count > 0)
        {
            var decision = await UnsavedChangesPrompt.ShowAsync(XamlRoot, dirty.Select(editor => editor.Path).ToArray(), "closing this pane");
            var saved = decision != UnsavedCloseDecision.Save || await SaveEditorsAsync(dirty);
            if (!UnsavedClosePolicy.CanProceed(decision, saved)) return;
        }
        var first = PaneLayoutService.EnumerateLeaves(next).FirstOrDefault(); _session = _session with { PaneTree = next, FocusedPaneId = first?.Id, ZoomedPaneId = null }; CommitAndRender();
    }

    private IReadOnlyList<CodeEditorControl> DirtyEditors => _paneBodies.Values.SelectMany(EditorsInBody).Where(editor => editor.IsDirty).Distinct().ToArray();

    private IReadOnlyList<CodeEditorControl> DirtyEditorsForPane(Guid paneId)
        => _paneBodies.TryGetValue(paneId, out var body) ? EditorsInBody(body).Where(editor => editor.IsDirty).Distinct().ToArray() : [];

    private static IEnumerable<CodeEditorControl> EditorsInBody(FrameworkElement body)
    {
        if (body is CodeEditorControl editor) yield return editor;
        else if (body is DiffViewerControl diff)
            foreach (var nested in diff.DirtyEditors) yield return nested;
    }

    private static async Task<bool> SaveEditorsAsync(IEnumerable<CodeEditorControl> editors)
    {
        foreach (var editor in editors.Distinct())
            if (!await editor.SaveAsync()) return false;
        return true;
    }

    private void UpdateTerminalMetadata(Guid paneId, string? title, string? cwd)
    {
        if (paneId == _session.FocusedPaneId)
        {
            _session = _session with { AutomaticTitle = string.IsNullOrWhiteSpace(title) ? _session.AutomaticTitle : title, LastKnownWorkingDirectory = string.IsNullOrWhiteSpace(cwd) ? _session.LastKnownWorkingDirectory : cwd };
            Commit();
        }
    }

    private string EffectiveTerminalThemeId()
    {
        var theme = ActualTheme;
        return theme == ElementTheme.Light ? _services.Settings.Themes.LightThemeId : _services.Settings.Themes.DarkThemeId;
    }

    private string PaneTitle(ContentPaneNode leaf) => leaf.Content switch
    {
        TerminalPaneDescriptor t => (t.IsElevated ? "🛡 " : string.Empty) + (_services.ShellProfiles.AllProfiles.FirstOrDefault(p => p.Id == t.ProfileId)?.DisplayName ?? "Terminal") + (t.IsElevated ? " — Administrator" : string.Empty),
        FilePaneDescriptor f => Path.GetFileName(f.Path),
        DiffPaneDescriptor { Source: DiffSourceKind.Commit, Commit: { } commit } => $"Commit {commit[..Math.Min(7, commit.Length)]}",
        DiffPaneDescriptor d => $"Diff: {Path.GetFileName(d.Path)}",
        _ => "Pane"
    };

    private void Commit() => _updated(_session);
    private void CommitAndRender() { Commit(); Render(); }

    private void DisposePane(Guid paneId)
    {
        if (!_paneBodies.Remove(paneId, out var body)) return;
        if (_terminals.ContainsKey(paneId)) return; // terminal lifetime is owned by ITerminalRuntime
        if (body is IDisposable disposable) disposable.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Content = null;
        var terminalIds = _terminals.Keys.ToHashSet();
        foreach (var terminal in _terminals.Values) terminal.Dispose();
        _terminals.Clear();
        foreach (var (id, body) in _paneBodies.ToArray())
            if (!terminalIds.Contains(id) && body is IDisposable disposable) disposable.Dispose();
        _paneBodies.Clear();
        GC.SuppressFinalize(this);
    }

    private interface ITerminalRuntime : IDisposable
    {
        int? ProcessId { get; }
        string? CurrentDirectory { get; }
        ShellProfile Profile { get; }
        bool IsElevated { get; }
        void WriteInput(string input);
        string TakeSelectedText();
        IReadOnlyList<TerminalHistoryMatch> SearchOutput(string query, int maxResults);
        void ApplyAppearance(AppSettings settings, string themeId);
    }

    private sealed class NormalRuntime(TerminalHostControl host, ShellProfile profile) : ITerminalRuntime
    {
        public int? ProcessId => host.ProcessId;
        public string? CurrentDirectory => host.CurrentDirectory;
        public ShellProfile Profile { get; } = profile;
        public bool IsElevated => false;
        public void WriteInput(string input) => host.WriteInput(input);
        public string TakeSelectedText() => host.TakeSelectedText();
        public IReadOnlyList<TerminalHistoryMatch> SearchOutput(string query, int maxResults) => host.SearchOutput(query, maxResults);
        public void ApplyAppearance(AppSettings settings, string themeId) => host.ApplyAppearance(themeId, settings.FontFamily, settings.FontSize, settings.CursorShape, settings.BlinkCursor);
        public void Dispose() => host.Dispose();
    }

    private sealed class ElevatedRuntime(ElevatedTerminalHostControl host, ElevatedTerminalConnection connection, ShellProfile profile, string? workingDirectory) : ITerminalRuntime
    {
        public int? ProcessId => connection.RemoteProcessId ?? connection.HelperProcessId;
        public string? CurrentDirectory { get; } = workingDirectory;
        public ShellProfile Profile { get; } = profile;
        public bool IsElevated => true;
        public void WriteInput(string input) => connection.WriteInput(input);
        public string TakeSelectedText() => host.TakeSelectedText();
        public IReadOnlyList<TerminalHistoryMatch> SearchOutput(string query, int maxResults) => host.SearchOutput(query, maxResults);
        public void ApplyAppearance(AppSettings settings, string themeId) => host.ApplyAppearance(themeId, settings.FontFamily, settings.FontSize, settings.CursorShape, settings.BlinkCursor);
        public void Dispose() { host.Dispose(); connection.Dispose(); }
    }
}
