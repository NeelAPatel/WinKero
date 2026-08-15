using System.Collections.ObjectModel;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using WinKero.App.Controls;
using WinKero.App.DesignSystem;
using WinKero.App.Dialogs;
using WinKero.App.Panels;
using WinKero.App.Services;
using WinKero.Core.Editor;
using WinKero.Core.Git;
using WinKero.Core.Models;
using WinKero.Core.Panes;
using WinKero.Core.Projects;
using WinKero.Core.Services;

namespace WinKero.App;

public sealed partial class MainWindow : Window
{
    private readonly App _app;
    private readonly AppServices _services;
    private WindowState _state;
    private readonly ObservableCollection<ProjectListItem> _projectItems = [];
    private readonly MruService<Guid> _sessionMru = new();
    private PaneWorkspaceControl? _paneControl;
    private readonly Dictionary<Guid, PaneWorkspaceControl> _sessionWorkspaces = [];
    private readonly Dictionary<RightPanelKind, RightPanelCacheEntry> _rightPanelCache = [];
    private int _previousRightPanelIndex = -1;
    private bool _rightPanelNavigationReady;
    private Point _resizeStart;
    private double _resizeWidth;
    private bool _resizingLeft;
    private bool _resizingRight;
    private CancellationTokenSource? _refreshCts;
    private Guid? _dragSourceSessionId;
    private Guid? _dragTargetSessionId;
    private bool _allowWindowClose;
    private bool _windowClosePromptActive;
    private const string SessionDragFormat = "application/x-winkero-session";

    private sealed record RightPanelCacheEntry(string Signature, FrameworkElement Panel);

    public event EventHandler? StateChanged;


    public MainWindow(App app, AppServices services, WindowState state)
    {
        _app = app;
        _services = services;
        _state = StatePersistenceService.MigrateAndValidate(new AppState { Windows = [state] }).Windows[0];
        InitializeComponent();
        _app.RegisterUiDensityRoot(MainRoot);
        ApplyAppearanceTheme(_services.Settings.Appearance);
        Title = "WinKero";
        ExtendsContentIntoTitleBar = true;
        ApplyUiDensityMode(_services.Settings.UiDensity);
        TryApplyBackdrop();
        RestoreWindowPlacement();
        ProjectList.ItemsSource = _projectItems;
        ApplySettingsToChrome();
        WireCommands();
        MainRoot.Loaded += MainRoot_Loaded;
        AppWindow.Closing += AppWindow_Closing;
        Closed += (_, _) =>
        {
            ResetRightPanelCache();
            DisposeAllSessionWorkspaces();
        };
        RestoreSidebarState();
        RebuildProjectList();
        RebuildTabs();
        SelectRightPanel(_state.SelectedRightPanel);
        RefreshWorkspace();
    }

    public string AppVersionText { get; } = $"v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"}";
    public void ShowStartupError(Exception exception) => ShowError("WinKero recovered from a startup problem", exception.Message);

    public void ApplyAppearanceTheme(AppearanceMode mode)
    {
        MainRoot.RequestedTheme = mode switch
        {
            AppearanceMode.Light => ElementTheme.Light,
            AppearanceMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }


    public void ApplyUiDensityMode(UiDensityMode mode)
    {
        var legacy = mode == UiDensityMode.Legacy;
        LegacyTitleBar.Visibility = legacy ? Visibility.Visible : Visibility.Collapsed;
        NativeTitleBar.Visibility = legacy ? Visibility.Collapsed : Visibility.Visible;
        SetTitleBar(legacy ? LegacyTitleDragRegion : NativeTitleBar);
    }


    public WindowState CaptureState()
    {
        var appWindow = AppWindow;
        var presenter = appWindow.Presenter as OverlappedPresenter;
        return _state with
        {
            LeftSidebarVisible = LeftSidebar.Visibility == Visibility.Visible,
            RightSidebarVisible = RightSidebar.Visibility == Visibility.Visible,
            LeftSidebarWidth = LeftColumn.Width.IsAbsolute ? LeftColumn.Width.Value : _state.LeftSidebarWidth,
            RightSidebarWidth = RightColumn.Width.IsAbsolute ? RightColumn.Width.Value : _state.RightSidebarWidth,
            Width = appWindow.Size.Width,
            Height = appWindow.Size.Height,
            X = appWindow.Position.X,
            Y = appWindow.Position.Y,
            Maximized = presenter?.State == OverlappedPresenterState.Maximized
        };
    }

    private ProjectState? CurrentProject => _state.SelectedProjectId is { } id ? _state.Projects.FirstOrDefault(p => p.Id == id) : null;
    private SessionState? CurrentSession => CurrentProject is { } p && p.SelectedSessionId is { } id ? p.Sessions.FirstOrDefault(s => s.Id == id) : null;

    private void WireCommands()
    {
        NewProjectButton.Click += async (_, _) => await OpenProjectAsync();
        NewWindowButton.Click += (_, _) => _app.CreateWindow(new WindowState());
        SettingsButton.Click += (_, _) => OpenSettings();
        LegacyToggleLeftSidebarButton.Click += (_, _) => ToggleLeftSidebar();
        LegacyToggleRightSidebarButton.Click += (_, _) => ToggleRightSidebar();
        NativeToggleRightSidebarButton.Click += (_, _) => ToggleRightSidebar();
        LegacyCommandPaletteButton.Click += async (_, _) => await OpenCommandPaletteAsync();
        NativeCommandPaletteButton.Click += async (_, _) => await OpenCommandPaletteAsync();
        NewSessionSplitButton.Click += (_, _) => CreateNewSession(_services.ShellProfiles.DefaultProfile, ShellLaunchMode.Normal);
        NewSessionSplitButton.Flyout = BuildShellFlyout();
        BranchButton.Click += async (_, _) => await OpenBranchFlyoutAsync();
        LeftResizeGrip.PointerPressed += ResizeGrip_PointerPressed;
        LeftResizeGrip.PointerMoved += ResizeGrip_PointerMoved;
        LeftResizeGrip.PointerReleased += ResizeGrip_PointerReleased;
        RightResizeGrip.PointerPressed += ResizeGrip_PointerPressed;
        RightResizeGrip.PointerMoved += ResizeGrip_PointerMoved;
        RightResizeGrip.PointerReleased += ResizeGrip_PointerReleased;
        AddShortcut(VirtualKey.P, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, async () => await OpenCommandPaletteAsync());
        AddShortcut(VirtualKey.T, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => CreateNewSession(_services.ShellProfiles.DefaultProfile, ShellLaunchMode.Normal));
        AddShortcut(VirtualKey.N, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => _app.CreateWindow(new WindowState()));
        AddShortcut(VirtualKey.B, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, ToggleLeftSidebar);
        AddShortcut(VirtualKey.G, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => SelectRightPanel(RightPanelKind.Git));
        AddShortcut(VirtualKey.E, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => SelectRightPanel(RightPanelKind.Files));
        AddShortcut(VirtualKey.I, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => SelectRightPanel(RightPanelKind.Info));
        AddShortcut(VirtualKey.Tab, VirtualKeyModifiers.Control, SwitchMruSession);
        AddShortcut(VirtualKey.D, VirtualKeyModifiers.Menu | VirtualKeyModifiers.Shift, () => _paneControl?.SplitFocusedWithSameProfile(PaneSplitDirection.Right));
        AddShortcut(VirtualKey.Enter, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => _paneControl?.ToggleFocusedPaneZoom());
        AddShortcut(VirtualKey.W, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, async () => { if (_paneControl is not null) await _paneControl.CloseFocusedPaneAsync(); });
        AddShortcut(VirtualKey.C, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => _paneControl?.CopyFocusedTerminalSelection());
        AddShortcut(VirtualKey.V, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, async () => { if (_paneControl is not null) await _paneControl.PasteIntoFocusedTerminalAsync(); });
        AddShortcut(VirtualKey.F, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, async () => { if (_paneControl is not null) await _paneControl.ShowTerminalSearchAsync(); });
        AddShortcut(VirtualKey.Left, VirtualKeyModifiers.Menu, () => _paneControl?.FocusPane(PaneNavigationDirection.Left));
        AddShortcut(VirtualKey.Right, VirtualKeyModifiers.Menu, () => _paneControl?.FocusPane(PaneNavigationDirection.Right));
        AddShortcut(VirtualKey.Up, VirtualKeyModifiers.Menu, () => _paneControl?.FocusPane(PaneNavigationDirection.Up));
        AddShortcut(VirtualKey.Down, VirtualKeyModifiers.Menu, () => _paneControl?.FocusPane(PaneNavigationDirection.Down));
        AddShortcut(VirtualKey.Left, VirtualKeyModifiers.Menu | VirtualKeyModifiers.Shift, () => _paneControl?.ResizeFocusedPane(PaneNavigationDirection.Left));
        AddShortcut(VirtualKey.Right, VirtualKeyModifiers.Menu | VirtualKeyModifiers.Shift, () => _paneControl?.ResizeFocusedPane(PaneNavigationDirection.Right));
        AddShortcut(VirtualKey.Up, VirtualKeyModifiers.Menu | VirtualKeyModifiers.Shift, () => _paneControl?.ResizeFocusedPane(PaneNavigationDirection.Up));
        AddShortcut(VirtualKey.Down, VirtualKeyModifiers.Menu | VirtualKeyModifiers.Shift, () => _paneControl?.ResizeFocusedPane(PaneNavigationDirection.Down));
    }

    private void MainRoot_Loaded(object sender, RoutedEventArgs e)
    {
        MainRoot.Loaded -= MainRoot_Loaded;
        _rightPanelNavigationReady = true;
        _ = ShowRightPanelAsync(_state.SelectedRightPanel, animate: false);
    }
    private void NativeTitleBar_PaneToggleRequested(TitleBar sender, object args) => ToggleLeftSidebar();

    private void AddShortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action action)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += (_, args) => { action(); args.Handled = true; };
        MainRoot.KeyboardAccelerators.Add(accelerator);
    }

    private async Task OpenProjectAsync()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FolderPicker();
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync();
            if (folder is null) return;
            var project = WorkspaceStateService.CreateProject(folder.Path, _services.ShellProfiles.DefaultProfile.Id);
            _state = WorkspaceStateService.AddProject(_state, project);
            RebuildProjectList();
            RebuildTabs();
            RefreshWorkspace();
            NotifyStateChanged();
        }
        catch (Exception ex) { ShowError("Could not open project", ex.Message); }
    }

    private void CreateNewSession(ShellProfile profile, ShellLaunchMode launchMode)
    {
        if (CurrentProject is not { } project) { ShowInfo("Open a project before creating a terminal session."); return; }
        project = WorkspaceStateService.AddSession(project, profile.Id, out var session);
        if (launchMode == ShellLaunchMode.Administrator)
        {
            project = WorkspaceStateService.UpdateSession(project, session.Id, s => s with { PaneTree = new ContentPaneNode(((ContentPaneNode)s.PaneTree).Id, ((ContentPaneNode)s.PaneTree).Content is TerminalPaneDescriptor t ? t with { IsElevated = true } : ((ContentPaneNode)s.PaneTree).Content) });
        }
        ReplaceProject(project);
        RebuildTabs();
        RefreshWorkspace();
        NotifyStateChanged();
    }

    private MenuFlyout BuildShellFlyout()
    {
        var flyout = new MenuFlyout();
        AddProfileGroup(flyout, _services.ShellProfiles.VisibleProfiles.Where(p => p.Source is ShellProfileSource.BuiltIn or ShellProfileSource.Detected), null);
        AddProfileGroup(flyout, _services.ShellProfiles.VisibleProfiles.Where(p => p.Source == ShellProfileSource.Wsl), "WSL");
        AddProfileGroup(flyout, _services.ShellProfiles.VisibleProfiles.Where(p => p.Source == ShellProfileSource.Developer), "Developer");
        var elevated = _services.ShellProfiles.VisibleProfiles.Where(p => p.SupportsElevation).ToArray();
        if (elevated.Length > 0)
        {
            var admin = new MenuFlyoutSubItem { Text = "Administrator", Icon = new FontIcon { Glyph = "\uE72E" } };
            foreach (var profile in elevated) admin.Items.Add(ProfileMenuItem(profile, ShellLaunchMode.Administrator));
            flyout.Items.Add(new MenuFlyoutSeparator()); flyout.Items.Add(admin);
        }
        AddProfileGroup(flyout, _services.ShellProfiles.VisibleProfiles.Where(p => p.Source == ShellProfileSource.Custom), "Custom");
        flyout.Items.Add(new MenuFlyoutSeparator());
        var configure = new MenuFlyoutItem { Text = "Configure shell profiles…", Icon = new SymbolIcon(Symbol.Setting) };
        configure.Click += (_, _) => OpenSettings("Terminal");
        flyout.Items.Add(configure);
        return flyout;
    }

    private void AddProfileGroup(MenuFlyout flyout, IEnumerable<ShellProfile> profiles, string? group)
    {
        var list = profiles.ToArray(); if (list.Length == 0) return;
        if (group is null) foreach (var p in list) flyout.Items.Add(ProfileMenuItem(p, ShellLaunchMode.Normal));
        else
        {
            var sub = new MenuFlyoutSubItem { Text = group };
            foreach (var p in list) sub.Items.Add(ProfileMenuItem(p, ShellLaunchMode.Normal));
            flyout.Items.Add(sub);
        }
    }

    private MenuFlyoutItem ProfileMenuItem(ShellProfile profile, ShellLaunchMode mode)
    {
        var item = new MenuFlyoutItem { Text = (profile.Id == _services.ShellProfiles.DefaultProfile.Id ? "★ " : string.Empty) + profile.DisplayName, Tag = profile };
        item.Click += (_, _) => CreateNewSession(profile, mode);
        return item;
    }

    private void RebuildProjectList()
    {
        _projectItems.Clear();
        foreach (var project in _state.Projects) _projectItems.Add(new(project.Id, project.DisplayTitle, $"{project.Sessions.Count} session{(project.Sessions.Count == 1 ? string.Empty : "s")}"));
        if (_state.SelectedProjectId is { } id)
            ProjectList.SelectedItem = _projectItems.FirstOrDefault(p => p.Id == id);
    }

    private void RebuildTabs()
    {
        PruneSessionWorkspaces();
        SessionTabs.TabItems.Clear();
        if (CurrentProject is not { } project) return;
        foreach (var session in project.Sessions)
        {
            var tab = new TabViewItem { Header = session.DisplayTitle, Tag = session.Id, IsClosable = true, IconSource = SessionIcon(session) };
            tab.ContextFlyout = BuildTabContextMenu(session.Id);
            SessionTabs.TabItems.Add(tab);
            if (project.SelectedSessionId == session.Id) SessionTabs.SelectedItem = tab;
        }
    }

    private static IconSource SessionIcon(SessionState session) => ((ContentPaneNode?)session.PaneTree)?.Content switch
    {
        FilePaneDescriptor => new SymbolIconSource { Symbol = Symbol.Document },
        DiffPaneDescriptor => new SymbolIconSource { Symbol = Symbol.Edit },
        _ => new FontIconSource { Glyph = "\uE756" }
    };

    private MenuFlyout BuildTabContextMenu(Guid sessionId)
    {
        var flyout = new MenuFlyout();
        void Add(string text, Action action) { var item = new MenuFlyoutItem { Text = text }; item.Click += (_, _) => action(); flyout.Items.Add(item); }
        void AddAsync(string text, Func<Task> action) { var item = new MenuFlyoutItem { Text = text }; item.Click += async (_, _) => await action(); flyout.Items.Add(item); }
        Add("Rename…", async () => await RenameSessionAsync(sessionId));
        Add("Use Automatic Title", () => MutateCurrentProject(p => WorkspaceStateService.UseAutomaticSessionTitle(p, sessionId)));
        flyout.Items.Add(new MenuFlyoutSeparator());
        AddAsync("Close", () => CloseSessionAsync(sessionId));
        AddAsync("Close Others", () => CloseOtherSessionsAsync(sessionId));
        AddAsync("Close Tabs to the Right", () => CloseSessionsToRightAsync(sessionId));
        flyout.Items.Add(new MenuFlyoutSeparator());
        AddAsync("Close Files", () => CloseSessionsByTypeAsync<FilePaneDescriptor>());
        AddAsync("Close Diffs", () => CloseSessionsByTypeAsync<DiffPaneDescriptor>());
        flyout.Items.Add(new MenuFlyoutSeparator());
        AddAsync("Close All", CloseAllSessionsAsync);
        return flyout;
    }

    private async Task RenameSessionAsync(Guid sessionId)
    {
        var box = new TextBox { PlaceholderText = "Session title", MinWidth = WinKeroUi.DialogFieldMinWidth };
        var dialog = new ContentDialog { Title = "Rename session", Content = box, PrimaryButtonText = "Rename", CloseButtonText = "Cancel", XamlRoot = MainRoot.XamlRoot, DefaultButton = ContentDialogButton.Primary };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text)) MutateCurrentProject(p => WorkspaceStateService.RenameSession(p, sessionId, box.Text));
    }

    private async Task CloseSessionAsync(Guid id)
    {
        if (!await ConfirmSessionClosuresAsync([id], "closing this tab")) return;
        MutateCurrentProject(p => WorkspaceStateService.CloseSession(p, id, _services.ShellProfiles.DefaultProfile.Id));
    }

    private async Task CloseOtherSessionsAsync(Guid keepSessionId)
    {
        if (CurrentProject is not { } project) return;
        var closing = project.Sessions.Where(session => session.Id != keepSessionId).Select(session => session.Id).ToArray();
        if (!await ConfirmSessionClosuresAsync(closing, "closing the other tabs")) return;
        MutateCurrentProject(p => WorkspaceStateService.CloseOtherSessions(p, keepSessionId));
    }

    private async Task CloseSessionsToRightAsync(Guid sessionId)
    {
        if (CurrentProject is not { } project) return;
        var index = project.Sessions.FindIndex(session => session.Id == sessionId);
        if (index < 0) return;
        var closing = project.Sessions.Skip(index + 1).Select(session => session.Id).ToArray();
        if (!await ConfirmSessionClosuresAsync(closing, "closing tabs to the right")) return;
        MutateCurrentProject(p => WorkspaceStateService.CloseSessionsToRight(p, sessionId));
    }

    private async Task CloseSessionsByTypeAsync<T>() where T : PaneContentDescriptor
    {
        if (CurrentProject is not { } current) return;
        var closing = current.Sessions.Where(session => ContainsContent<T>(session.PaneTree)).Select(session => session.Id).ToArray();
        if (!await ConfirmSessionClosuresAsync(closing, $"closing {(typeof(T) == typeof(FilePaneDescriptor) ? "file" : "diff")} tabs")) return;
        MutateCurrentProject(project =>
        {
            var kept = project.Sessions.Where(s => !ContainsContent<T>(s.PaneTree)).ToList();
            if (kept.Count == 0) kept.Add(WorkspaceStateService.CreateTerminalSession(_services.ShellProfiles.DefaultProfile.Id, project.ResolvedDirectory));
            return project with { Sessions = kept, SelectedSessionId = kept.Any(s => s.Id == project.SelectedSessionId) ? project.SelectedSessionId : kept[0].Id };
        });
    }

    private async Task CloseAllSessionsAsync()
    {
        if (CurrentProject is not { } project) return;
        if (!await ConfirmSessionClosuresAsync(project.Sessions.Select(session => session.Id), "closing all tabs")) return;
        MutateCurrentProject(p =>
        {
            var session = WorkspaceStateService.CreateTerminalSession(_services.ShellProfiles.DefaultProfile.Id, p.ResolvedDirectory);
            return p with { Sessions = [session], SelectedSessionId = session.Id };
        });
    }

    private static bool ContainsContent<T>(PaneNode node) where T : PaneContentDescriptor => node switch { ContentPaneNode c => c.Content is T, SplitPaneNode s => ContainsContent<T>(s.First) || ContainsContent<T>(s.Second), _ => false };

    private void MutateCurrentProject(Func<ProjectState, ProjectState> mutation)
    {
        if (CurrentProject is not { } project) return;
        ReplaceProject(mutation(project));
        RebuildProjectList(); RebuildTabs(); RefreshWorkspace(); NotifyStateChanged();
    }

    private void ReplaceProject(ProjectState project)
    {
        var index = _state.Projects.FindIndex(p => p.Id == project.Id);
        if (index < 0) return;
        var projects = _state.Projects.ToList(); projects[index] = project;
        _state = _state with { Projects = projects, SelectedProjectId = project.Id };
    }

    private void ProjectList_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        DependencyObject? current = e.OriginalSource as DependencyObject;
        while (current is not null && current is not ListViewItem)
            current = VisualTreeHelper.GetParent(current);

        if (current is not ListViewItem container || container.Content is not ProjectListItem item) return;
        ProjectList.SelectedItem = item;
        _state = _state with { SelectedProjectId = item.Id };
        var project = _state.Projects.First(p => p.Id == item.Id);
        var menu = new MenuFlyout();
        void Add(string text, Action action, bool enabled = true) { var command = new MenuFlyoutItem { Text = text, IsEnabled = enabled }; command.Click += (_, _) => action(); menu.Items.Add(command); }
        Add("Rename…", async () => await RenameProjectAsync(project.Id));
        Add("Use Automatic Title", () => MutateProject(project.Id, WorkspaceStateService.UseAutomaticProjectTitle), project.TitleMode == TitleMode.Manual);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Pin Project Directory…", async () => await PinProjectDirectoryAsync(project.Id));
        Add("Use Automatic Project Directory", () => MutateProject(project.Id, WorkspaceStateService.UseAutomaticDirectory), project.DirectoryMode == ProjectDirectoryMode.Pinned);
        menu.Items.Add(new MenuFlyoutSeparator());
        var index = _state.Projects.FindIndex(p => p.Id == project.Id);
        Add("Move Up", () => MoveProject(project.Id, index - 1), index > 0);
        Add("Move Down", () => MoveProject(project.Id, index + 1), index >= 0 && index < _state.Projects.Count - 1);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Close Project", async () => await CloseProjectAsync(project.Id));
        menu.ShowAt(container);
        e.Handled = true;
    }

    private async Task RenameProjectAsync(Guid projectId)
    {
        var project = _state.Projects.FirstOrDefault(p => p.Id == projectId); if (project is null) return;
        var box = new TextBox { Text = project.DisplayTitle, MinWidth = WinKeroUi.DialogFieldMinWidth };
        box.Loaded += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        var dialog = new ContentDialog { XamlRoot = MainRoot.XamlRoot, Title = "Rename Project", Content = box, PrimaryButtonText = "Rename", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text)) MutateProject(projectId, p => WorkspaceStateService.RenameProject(p, box.Text));
    }

    private async Task PinProjectDirectoryAsync(Guid projectId)
    {
        var picker = new Windows.Storage.Pickers.FolderPicker(); picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is not null) MutateProject(projectId, p => WorkspaceStateService.PinDirectory(p, folder.Path));
    }

    private void MutateProject(Guid projectId, Func<ProjectState, ProjectState> mutation)
    {
        var index = _state.Projects.FindIndex(p => p.Id == projectId); if (index < 0) return;
        var projects = _state.Projects.ToList(); projects[index] = mutation(projects[index]);
        _state = _state with { Projects = projects, SelectedProjectId = projectId };
        RebuildProjectList(); RebuildTabs(); RefreshWorkspace(); NotifyStateChanged();
    }

    private void MoveProject(Guid projectId, int targetIndex)
    {
        _state = WorkspaceStateService.MoveProject(_state, projectId, targetIndex);
        RebuildProjectList(); NotifyStateChanged();
    }

    private async Task CloseProjectAsync(Guid projectId)
    {
        var project = _state.Projects.FirstOrDefault(item => item.Id == projectId);
        if (project is null) return;
        if (!await ConfirmSessionClosuresAsync(project.Sessions.Select(session => session.Id), "closing this project")) return;
        _state = WorkspaceStateService.CloseProject(_state, projectId);
        RebuildProjectList(); RebuildTabs(); RefreshWorkspace(); NotifyStateChanged();
    }

    private void ProjectList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not ProjectListItem item) return;
        _state = _state with { SelectedProjectId = item.Id };
        RebuildTabs(); RefreshWorkspace(); NotifyStateChanged();
    }

    private void SessionTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SessionTabs.SelectedItem is not TabViewItem { Tag: Guid id } || CurrentProject is not { } project || project.SelectedSessionId == id) return;
        _sessionMru.Activate(id);
        ReplaceProject(project with { SelectedSessionId = id });
        RefreshWorkspace(); NotifyStateChanged();
    }

    private void SessionTabs_TabDragStarting(TabView sender, TabViewTabDragStartingEventArgs args)
    {
        if (args.Tab.Tag is not Guid sourceId || CurrentProject is not { } project) { args.Cancel = true; return; }
        _dragSourceSessionId = sourceId;
        _dragTargetSessionId = project.SelectedSessionId;
        args.Data.SetData(SessionDragFormat, sourceId.ToString("D"));
        args.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void PaneWorkspace_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(SessionDragFormat) || _dragSourceSessionId is null) return;
        e.AcceptedOperation = DataPackageOperation.Move;
        e.DragUIOverride.Caption = "Split session into workspace";
        e.DragUIOverride.IsCaptionVisible = true;
        UpdatePaneDropHint(GetDropDirection(e.GetPosition(PaneWorkspace)));
        e.Handled = true;
    }

    private void PaneWorkspace_DragLeave(object sender, DragEventArgs e) => PaneDropHint.Visibility = Visibility.Collapsed;

    private async void PaneWorkspace_Drop(object sender, DragEventArgs e)
    {
        PaneDropHint.Visibility = Visibility.Collapsed;
        if (!e.DataView.Contains(SessionDragFormat) || CurrentProject is not { } project) return;
        string? raw = null;
        try { raw = await e.DataView.GetDataAsync(SessionDragFormat) as string; } catch { }
        if (!Guid.TryParse(raw, out var sourceId)) return;
        var targetId = _dragTargetSessionId ?? project.SelectedSessionId;
        _dragSourceSessionId = _dragTargetSessionId = null;
        if (targetId is null || sourceId == targetId) return;

        var source = project.Sessions.FirstOrDefault(x => x.Id == sourceId);
        var target = project.Sessions.FirstOrDefault(x => x.Id == targetId.Value);
        if (source is null || target is null) return;
        if (!await ConfirmSessionClosuresAsync([source.Id], "moving this session into a split")) return;
        var direction = GetDropDirection(e.GetPosition(PaneWorkspace));

        // Ensure the drop target is the visible live workspace before inserting the subtree.
        ReplaceProject(project with { SelectedSessionId = target.Id });
        RebuildTabs();
        RefreshWorkspace();
        if (_paneControl is null) return;
        try
        {
            _paneControl.InsertPaneSubtree(source.PaneTree, direction);
            project = CurrentProject ?? project;
            var sessions = project.Sessions.Where(x => x.Id != sourceId).ToList();
            ReplaceProject(project with { Sessions = sessions, SelectedSessionId = target.Id });
            RebuildProjectList(); RebuildTabs();
            _ = RefreshRightPanelAsync();
            NotifyStateChanged();
            e.AcceptedOperation = DataPackageOperation.Move;
            e.Handled = true;
        }
        catch (Exception ex) { ShowError("Could not split dragged session", ex.Message); }
    }

    private PaneSplitDirection GetDropDirection(Point point)
    {
        var width = Math.Max(1, PaneWorkspace.ActualWidth);
        var height = Math.Max(1, PaneWorkspace.ActualHeight);
        var x = point.X / width;
        var y = point.Y / height;
        if (x <= 0.28) return PaneSplitDirection.Left;
        if (x >= 0.72) return PaneSplitDirection.Right;
        if (y <= 0.28) return PaneSplitDirection.Up;
        if (y >= 0.72) return PaneSplitDirection.Down;
        return width >= height ? PaneSplitDirection.Right : PaneSplitDirection.Down;
    }

    private void UpdatePaneDropHint(PaneSplitDirection direction)
    {
        PaneDropHint.Visibility = Visibility.Visible;
        PaneDropHint.HorizontalAlignment = direction switch { PaneSplitDirection.Left => HorizontalAlignment.Left, PaneSplitDirection.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch };
        PaneDropHint.VerticalAlignment = direction switch { PaneSplitDirection.Up => VerticalAlignment.Top, PaneSplitDirection.Down => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch };
        PaneDropHint.Width = direction is PaneSplitDirection.Left or PaneSplitDirection.Right ? Math.Max(80, PaneWorkspace.ActualWidth * 0.48) : double.NaN;
        PaneDropHint.Height = direction is PaneSplitDirection.Up or PaneSplitDirection.Down ? Math.Max(60, PaneWorkspace.ActualHeight * 0.48) : double.NaN;
    }

    private void SessionTabs_TabDragCompleted(TabView sender, TabViewTabDragCompletedEventArgs args)
    {
        if (args.DropResult == DataPackageOperation.Move) return;
        if (CurrentProject is not { } project) return;
        var orderedIds = SessionTabs.TabItems.OfType<TabViewItem>().Select(t => t.Tag).OfType<Guid>().ToList();
        if (orderedIds.Count != project.Sessions.Count) return;
        var byId = project.Sessions.ToDictionary(x => x.Id);
        var sessions = orderedIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        if (sessions.Count != project.Sessions.Count) return;
        ReplaceProject(project with { Sessions = sessions });
        NotifyStateChanged();
    }

    private async void SessionTabs_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab.Tag is Guid id) await CloseSessionAsync(id);
    }

    private void SwitchMruSession()
    {
        if (CurrentProject is not { } project || project.Sessions.Count < 2) return;
        var current = project.SelectedSessionId;
        var target = _sessionMru.Items.FirstOrDefault(id => id != current && project.Sessions.Any(s => s.Id == id));
        if (target == Guid.Empty) target = project.Sessions.First(s => s.Id != current).Id;
        ReplaceProject(project with { SelectedSessionId = target }); RebuildTabs(); RefreshWorkspace(); NotifyStateChanged();
    }

    private void RefreshWorkspace()
    {
        _paneControl = null;
        PaneWorkspaceContent.Children.Clear();
        if (CurrentProject is not { } project || CurrentSession is not { } session)
        {
            PaneWorkspaceContent.Children.Add(BuildEmptyWorkspace());
            ProjectPathText.Text = string.Empty;
            _ = RefreshGitStatusAsync();
            return;
        }

        ProjectPathText.Text = project.ResolvedDirectory ?? project.PinnedDirectory ?? string.Empty;
        if (!_sessionWorkspaces.TryGetValue(session.Id, out var workspace))
        {
            workspace = new PaneWorkspaceControl(_services, project, session, OnSessionUpdated, ShowError);
            _sessionWorkspaces[session.Id] = workspace;
        }
        else workspace.UpdateProject(project);

        _paneControl = workspace;
        PaneWorkspaceContent.Children.Add(workspace);
        _ = RefreshGitStatusAsync();
        _ = RefreshRightPanelAsync();
    }

    private void PruneSessionWorkspaces()
    {
        var active = _state.Projects.SelectMany(p => p.Sessions).Select(s => s.Id).ToHashSet();
        foreach (var stale in _sessionWorkspaces.Keys.Where(id => !active.Contains(id)).ToArray())
        {
            _sessionWorkspaces[stale].Dispose();
            _sessionWorkspaces.Remove(stale);
        }
    }

    private async Task<bool> ConfirmSessionClosuresAsync(IEnumerable<Guid> sessionIds, string actionDescription)
    {
        var workspaces = sessionIds
            .Distinct()
            .Select(id => _sessionWorkspaces.GetValueOrDefault(id))
            .OfType<PaneWorkspaceControl>()
            .Distinct()
            .ToArray();
        return await ConfirmWorkspaceClosuresAsync(workspaces, actionDescription);
    }

    private async Task<bool> ConfirmWorkspaceClosuresAsync(IEnumerable<PaneWorkspaceControl> workspaces, string actionDescription)
    {
        var candidates = workspaces.Distinct().Where(workspace => workspace.HasUnsavedChanges).ToArray();
        if (candidates.Length == 0) return true;

        var paths = candidates.SelectMany(workspace => workspace.DirtyDocumentPaths).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var decision = await UnsavedChangesPrompt.ShowAsync(MainRoot.XamlRoot, paths, actionDescription);
        var saved = true;
        if (decision == UnsavedCloseDecision.Save)
        {
            foreach (var workspace in candidates)
            {
                if (await workspace.SaveAllDirtyEditorsAsync()) continue;
                saved = false;
                break;
            }
            if (!saved) ShowError("Could not close yet", "One or more documents could not be saved. They remain open so you can resolve the save or external-change error.");
        }
        return UnsavedClosePolicy.CanProceed(decision, saved);
    }

    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowWindowClose) return;

        // AppWindow.Closing has no async deferral. Always cancel the first close so the
        // final workspace snapshot reaches disk before the HWND can disappear. Dirty
        // buffers are resolved inside the same gate, then a second close is allowed.
        args.Cancel = true;
        if (_windowClosePromptActive) return;
        _windowClosePromptActive = true;
        try
        {
            var dirty = _sessionWorkspaces.Values.Where(workspace => workspace.HasUnsavedChanges).ToArray();
            if (dirty.Length > 0 && !await ConfirmWorkspaceClosuresAsync(dirty, "closing this WinKero window")) return;

            var closingState = CaptureState();
            try
            {
                await _app.PrepareWindowCloseAsync(this, closingState);
            }
            catch (Exception ex)
            {
                _services.LogError("Final state save", ex);
                ShowError("Could not safely close WinKero", "The final workspace state could not be saved. The window remains open so your session layout is not silently lost.");
                return;
            }

            _allowWindowClose = true;
            Close();
        }
        finally
        {
            _windowClosePromptActive = false;
        }
    }

    private void DisposeAllSessionWorkspaces()
    {
        PaneWorkspaceContent.Children.Clear();
        foreach (var workspace in _sessionWorkspaces.Values) workspace.Dispose();
        _sessionWorkspaces.Clear();
        _paneControl = null;
    }

    private FrameworkElement BuildEmptyWorkspace()
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 12, MaxWidth = 420 };
        panel.Children.Add(new FontIcon { Glyph = "\uE8B7", FontSize = 34, Opacity = 0.7 });
        panel.Children.Add(new TextBlock { Text = "Open a project folder to start", FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = "WinKero keeps terminal sessions, panes, files and Git context together per project.", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.7 });
        var button = new Button { Content = "Open Folder", HorizontalAlignment = HorizontalAlignment.Center }; button.Click += async (_, _) => await OpenProjectAsync(); panel.Children.Add(button);
        return panel;
    }

    private void OnSessionUpdated(SessionState session)
    {
        if (CurrentProject is not { } project) return;
        project = WorkspaceStateService.UpdateSession(project, session.Id, _ => session);
        if (project.DirectoryMode == ProjectDirectoryMode.Automatic && !string.IsNullOrWhiteSpace(session.LastKnownWorkingDirectory))
        {
            try
            {
                var resolved = ProjectDirectoryResolver.Resolve(session.LastKnownWorkingDirectory, ProjectDirectoryMode.Automatic, null);
                if (!string.Equals(project.ResolvedDirectory, resolved.Directory, StringComparison.OrdinalIgnoreCase))
                    project = project with { ResolvedDirectory = resolved.Directory, AutomaticTitle = Path.GetFileName(resolved.Directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) };
            }
            catch { }
        }
        ReplaceProject(project);
        _paneControl?.UpdateProject(project);
        RebuildProjectList(); RebuildTabs(); NotifyStateChanged();
    }

    private void OnFilesystemRenamed(string oldPath, string newPath)
    {
        if (CurrentProject is not { } project) return;
        var updated = WorkspaceStateService.RetargetPathReferences(project, oldPath, newPath);
        ReplaceProject(updated);
        foreach (var session in updated.Sessions)
        {
            if (!_sessionWorkspaces.TryGetValue(session.Id, out var workspace)) continue;
            workspace.UpdateProject(updated);
            workspace.ApplySessionStateAfterPathRename(session);
        }
        RebuildProjectList();
        RebuildTabs();
        RefreshWorkspace();
        NotifyStateChanged();
    }

    private async Task RefreshGitStatusAsync()
    {
        _refreshCts?.Cancel(); _refreshCts?.Dispose(); _refreshCts = new();
        var ct = _refreshCts.Token;
        if (CurrentProject is not { } project || string.IsNullOrWhiteSpace(project.ResolvedDirectory) || !IsGitRoot(project.ResolvedDirectory))
        {
            BranchText.Text = "No Git Repository"; AddedText.Text = DeletedText.Text = CleanStateText.Text = string.Empty; UpdateToolbarVisibility(false); return;
        }
        try
        {
            var statusTask = _services.Git.GetStatusAsync(project.ResolvedDirectory, ct);
            var statsTask = _services.Git.GetLineStatsAsync(project.ResolvedDirectory, ct);
            var status = await statusTask; var stats = await statsTask;
            BranchText.Text = status.Branch.Head ?? "Detached HEAD";
            AddedText.Text = stats.Added > 0 ? $"+{stats.Added}" : string.Empty;
            DeletedText.Text = stats.Deleted > 0 ? $"−{stats.Deleted}" : string.Empty;
            CleanStateText.Text = status.IsClean ? "● Clean" : $"● {status.Files.Count} changed";
            CleanStateText.Foreground = (Brush)Application.Current.Resources[status.IsClean ? "SystemFillColorSuccessBrush" : "SystemFillColorCautionBrush"];
            UpdateToolbarVisibility(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { BranchText.Text = "Git unavailable"; CleanStateText.Text = ex.Message; }
    }

    private void UpdateToolbarVisibility(bool isGit)
    {
        StatusToolbar.Visibility = _services.Settings.ToolbarVisibility switch
        {
            ToolbarVisibilityMode.Hide => Visibility.Collapsed,
            ToolbarVisibilityMode.Auto => isGit ? Visibility.Visible : Visibility.Collapsed,
            _ => Visibility.Visible
        };
    }

    private async Task OpenBranchFlyoutAsync()
    {
        if (CurrentProject is not { ResolvedDirectory: { } repo } || !IsGitRoot(repo)) return;
        try
        {
            var branches = await _services.Git.GetBranchesAsync(repo);
            var flyout = new Flyout { Placement = FlyoutPlacementMode.Top };
            var panel = new StackPanel { Width = WinKeroUi.BranchFlyoutWidth, MaxHeight = WinKeroUi.BranchFlyoutMaxHeight, Spacing = WinKeroUi.SpaceS, Padding = new Thickness(WinKeroUi.SpaceS) };
            var search = new AutoSuggestBox { PlaceholderText = "Filter branches…" };
            var list = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = WinKeroUi.BranchListMaxHeight, IsItemClickEnabled = true };
            var create = new Button { Content = "Create new branch…", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };

            void Fill(string query)
            {
                list.Items.Clear();
                foreach (var b in branches.Where(b => string.IsNullOrWhiteSpace(query) || b.Name.Contains(query, StringComparison.OrdinalIgnoreCase))) list.Items.Add(new BranchListItem(b));
                list.SelectedIndex = list.Items.Count > 0 ? 0 : -1;
                create.Content = string.IsNullOrWhiteSpace(query) ? "Create new branch…" : $"Create branch ‘{query.Trim()}’…";
            }

            async Task SwitchAsync(BranchListItem item)
            {
                if (item.Branch.IsCurrent) { flyout.Hide(); return; }
                flyout.Hide();
                try { await _services.Git.SwitchBranchAsync(repo, item.Branch.Name); await RefreshGitStatusAsync(); await RefreshRightPanelAsync(); }
                catch (Exception ex) { ShowError("Could not switch branch", ex.Message); }
            }

            Fill(string.Empty);
            search.TextChanged += (_, e) => { if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput) Fill(search.Text); };
            search.KeyDown += async (_, e) =>
            {
                if (e.Key == VirtualKey.Down && list.Items.Count > 0) { list.Focus(FocusState.Keyboard); list.SelectedIndex = Math.Max(0, list.SelectedIndex); e.Handled = true; }
                else if (e.Key == VirtualKey.Enter && list.SelectedItem is BranchListItem selected) { await SwitchAsync(selected); e.Handled = true; }
                else if (e.Key == VirtualKey.Escape) { flyout.Hide(); e.Handled = true; }
            };
            list.ItemClick += async (_, e) => { if (e.ClickedItem is BranchListItem item) await SwitchAsync(item); };
            list.KeyDown += async (_, e) =>
            {
                if (e.Key == VirtualKey.Enter && list.SelectedItem is BranchListItem item) { await SwitchAsync(item); e.Handled = true; }
                else if (e.Key == VirtualKey.Escape) { flyout.Hide(); e.Handled = true; }
            };
            create.Click += async (_, _) =>
            {
                var proposed = search.Text.Trim();
                if (string.IsNullOrWhiteSpace(proposed))
                {
                    var box = new TextBox { PlaceholderText = "feature/my-branch", Width = WinKeroUi.BranchFlyoutWidth };
                    var dialog = new ContentDialog { XamlRoot = MainRoot.XamlRoot, Title = "Create Branch", Content = box, PrimaryButtonText = "Create", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
                    if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
                    proposed = box.Text.Trim();
                }
                if (string.IsNullOrWhiteSpace(proposed)) return;
                if (branches.Any(b => string.Equals(b.Name, proposed, StringComparison.OrdinalIgnoreCase))) { ShowInfo($"Branch ‘{proposed}’ already exists."); return; }
                flyout.Hide();
                try { await _services.Git.CreateBranchAsync(repo, proposed); await RefreshGitStatusAsync(); await RefreshRightPanelAsync(); }
                catch (Exception ex) { ShowError("Could not create branch", ex.Message); }
            };

            panel.Children.Add(search); panel.Children.Add(list); panel.Children.Add(create); flyout.Content = panel; flyout.ShowAt(BranchButton); search.Focus(FocusState.Programmatic);
        }
        catch (Exception ex) { ShowError("Could not load branches", ex.Message); }
    }

    private void RightPanelSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem?.Tag is not string tag || !Enum.TryParse<RightPanelKind>(tag, out var panel)) return;
        _state = _state with { SelectedRightPanel = panel };
        if (_rightPanelNavigationReady)
            _ = ShowRightPanelAsync(panel, animate: true);
        NotifyStateChanged();
    }

    private void SelectRightPanel(RightPanelKind kind)
    {
        var target = RightPanelSelector.Items.FirstOrDefault(i => string.Equals(i.Tag as string, kind.ToString(), StringComparison.Ordinal));
        _state = _state with { SelectedRightPanel = kind };
        if (target is not null && !ReferenceEquals(RightPanelSelector.SelectedItem, target))
        {
            RightPanelSelector.SelectedItem = target;
            return;
        }

        if (_rightPanelNavigationReady)
            _ = ShowRightPanelAsync(kind, animate: false);
    }

    private Task RefreshRightPanelAsync() => ShowRightPanelAsync(_state.SelectedRightPanel, animate: false);

        private async Task ShowRightPanelAsync(RightPanelKind kind, bool animate)
    {
        if (!_rightPanelNavigationReady || RightSidebar.Visibility != Visibility.Visible) return;

        var panel = GetOrCreateRightPanel(kind);
        if (RightPanelFrame.Content is RightPanelHostPage currentPage &&
            ReferenceEquals(currentPage.Panel, panel))
        {
            if (panel is IRefreshablePanel currentRefreshable)
                await currentRefreshable.RefreshAsync();
            return;
        }

        var currentIndex = RightPanelSelector.Items.IndexOf(RightPanelSelector.SelectedItem);
        var token = RightPanelNavigationRegistry.Register(panel);
        bool navigated;

        try
        {
            if (animate &&
                _previousRightPanelIndex >= 0 &&
                currentIndex >= 0 &&
                currentIndex != _previousRightPanelIndex)
            {
                var effect = currentIndex > _previousRightPanelIndex
                    ? SlideNavigationTransitionEffect.FromRight
                    : SlideNavigationTransitionEffect.FromLeft;

                navigated = RightPanelFrame.Navigate(
                    typeof(RightPanelHostPage),
                    token,
                    new SlideNavigationTransitionInfo { Effect = effect });
            }
            else
            {
                navigated = RightPanelFrame.Navigate(
                    typeof(RightPanelHostPage),
                    token);
            }
        }
        catch
        {
            RightPanelNavigationRegistry.Release(token);
            throw;
        }

        if (!navigated)
        {
            RightPanelNavigationRegistry.Release(token);
            return;
        }

        if (currentIndex >= 0)
            _previousRightPanelIndex = currentIndex;

        if (panel is IRefreshablePanel refreshable)
            await refreshable.RefreshAsync();
    }

    private FrameworkElement GetOrCreateRightPanel(RightPanelKind kind)
    {
        var signature = RightPanelSignature(kind);
        if (_rightPanelCache.TryGetValue(kind, out var cached) && string.Equals(cached.Signature, signature, StringComparison.Ordinal))
            return cached.Panel;

        if (cached is not null)
        {
            if (RightPanelFrame.Content is RightPanelHostPage page && ReferenceEquals(page.Panel, cached.Panel))
                page.DetachPanel();
            if (cached.Panel is IDisposable disposable) disposable.Dispose();
            _rightPanelCache.Remove(kind);
        }

        FrameworkElement panel = kind switch
        {
            RightPanelKind.Files => new FilesPanel(_services, CurrentProject, OpenFileFromPanel, OpenFileToSideFromPanel, path => _paneControl?.ChangeDirectoryInFocusedTerminalAsync(path) ?? Task.CompletedTask, OnFilesystemRenamed, ShowError),
            RightPanelKind.Git => new GitPanel(_services, CurrentProject, OpenDiffFromPanel, OpenCommitDiffFromPanel, OpenFileFromPanel, ShowError),
            _ => new InfoPanel(_services, CurrentProject, _paneControl, ShowError)
        };

        _rightPanelCache[kind] = new RightPanelCacheEntry(signature, panel);
        return panel;
    }

    private string RightPanelSignature(RightPanelKind kind)
    {
        var project = CurrentProject;
        var projectRoot = project?.ResolvedDirectory ?? project?.PinnedDirectory ?? string.Empty;
        var projectKey = $"{project?.Id:N}|{projectRoot}";
        return kind == RightPanelKind.Info ? $"{projectKey}|{CurrentSession?.Id:N}" : projectKey;
    }

    private void ResetRightPanelCache()
    {
        if (RightPanelFrame.Content is RightPanelHostPage page)
            page.DetachPanel();

        RightPanelFrame.Content = null;
        foreach (var entry in _rightPanelCache.Values)
            if (entry.Panel is IDisposable disposable) disposable.Dispose();
        _rightPanelCache.Clear();
        _previousRightPanelIndex = -1;
    }

    private void OpenFileFromPanel(string path)
    {
        if (CurrentProject is not { } project) return;
        project = WorkspaceStateService.AddFileSession(project, path, out _); ReplaceProject(project); RebuildTabs(); RefreshWorkspace(); NotifyStateChanged();
    }

    private void OpenFileToSideFromPanel(string path) => _paneControl?.OpenFileToSide(path);

    private void OpenDiffFromPanel(string path, bool staged)
    {
        if (CurrentProject is not { } project) return;
        project = WorkspaceStateService.AddDiffSession(project, path, staged ? DiffSourceKind.Staged : DiffSourceKind.WorkingTree, out _); ReplaceProject(project); RebuildTabs(); RefreshWorkspace(); NotifyStateChanged();
    }

    private void OpenCommitDiffFromPanel(string commitHash)
    {
        if (CurrentProject is not { } project) return;
        project = WorkspaceStateService.AddCommitDiffSession(project, commitHash, out _);
        ReplaceProject(project); RebuildTabs(); RefreshWorkspace(); NotifyStateChanged();
    }

    private async Task OpenCommandPaletteAsync()
    {
        var dialog = new CommandPaletteDialog(_services, CurrentProject, MainRoot.XamlRoot);
        var result = await dialog.ShowAsync();
        if (result is null) return;
        switch (result.Kind)
        {
            case CommandPaletteResultKind.OpenFile when result.Path is not null: OpenFileFromPanel(result.Path); break;
            case CommandPaletteResultKind.NewSession when result.Profile is not null: CreateNewSession(result.Profile, result.Elevated ? ShellLaunchMode.Administrator : ShellLaunchMode.Normal); break;
            case CommandPaletteResultKind.SwitchSession when result.SessionId is { } sessionId: SelectSession(sessionId); break;
            case CommandPaletteResultKind.NewProject: await OpenProjectAsync(); break;
            case CommandPaletteResultKind.Settings: OpenSettings(); break;
            case CommandPaletteResultKind.Panel when result.Panel is { } panel: SelectRightPanel(panel); break;
            case CommandPaletteResultKind.SplitPane when result.Profile is not null && result.SplitDirection is { } direction:
                _paneControl?.SplitFocusedTerminal(direction, result.Profile.Id, result.Elevated); break;
            case CommandPaletteResultKind.EqualizePanes: _paneControl?.EqualizePanes(); break;
            case CommandPaletteResultKind.ToggleZoom: _paneControl?.ToggleFocusedPaneZoom(); break;
        }
    }

    private void SelectSession(Guid sessionId)
    {
        if (CurrentProject is not { } project || !project.Sessions.Any(s => s.Id == sessionId)) return;
        ReplaceProject(project with { SelectedSessionId = sessionId });
        _sessionMru.Activate(sessionId);
        RebuildTabs();
        RefreshWorkspace();
        NotifyStateChanged();
    }

    private void OpenSettings(string? section = null)
    {
        var window = new SettingsWindow(_app, _services, section);
        window.SettingsChanged += async (_, _) =>
        {
            ApplyAppearanceTheme(_services.Settings.Appearance);
            ApplySettingsToChrome();
            NewSessionSplitButton.Flyout = BuildShellFlyout();
            foreach (var workspace in _sessionWorkspaces.Values) workspace.ApplySettings();
            ResetRightPanelCache();
            await RefreshGitStatusAsync();
            await RefreshRightPanelAsync();
        };
        window.Activate();
    }

    private void ApplySettingsToChrome()
    {
        if (WinKeroUi.IsLegacy(_services.Settings))
        {
            ProjectList.FontSize = Math.Clamp(_services.Settings.SidebarFontSize, 9, 18);
            RightPanelSelector.FontSize = Math.Clamp(_services.Settings.SidebarFontSize - 1, 9, 18);
            SessionTabs.FontSize = Math.Clamp(_services.Settings.SidebarFontSize - 1, 9, 18);
        }
        else
        {
            ProjectList.ClearValue(Control.FontSizeProperty);
            RightPanelSelector.ClearValue(Control.FontSizeProperty);
            SessionTabs.ClearValue(Control.FontSizeProperty);
        }

        UpdateToolbarVisibility(CurrentProject?.ResolvedDirectory is { } directory && IsGitRoot(directory));
    }

    private void ToggleLeftSidebar()
    {
        var visible = LeftSidebar.Visibility != Visibility.Visible; LeftSidebar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed; LeftResizeGrip.Visibility = LeftSidebar.Visibility; LeftColumn.Width = visible ? new GridLength(Math.Clamp(_state.LeftSidebarWidth, 160, 360)) : new GridLength(0); NotifyStateChanged();
    }

    private void ToggleRightSidebar()
    {
        var visible = RightSidebar.Visibility != Visibility.Visible; RightSidebar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed; RightResizeGrip.Visibility = RightSidebar.Visibility; RightColumn.Width = visible ? new GridLength(Math.Clamp(_state.RightSidebarWidth, 280, 520)) : new GridLength(0); if (visible) _ = RefreshRightPanelAsync(); NotifyStateChanged();
    }

    private void RestoreSidebarState()
    {
        LeftColumn.Width = _state.LeftSidebarVisible ? new GridLength(_state.LeftSidebarWidth) : new GridLength(0); LeftSidebar.Visibility = LeftResizeGrip.Visibility = _state.LeftSidebarVisible ? Visibility.Visible : Visibility.Collapsed;
        RightColumn.Width = _state.RightSidebarVisible ? new GridLength(_state.RightSidebarWidth) : new GridLength(0); RightSidebar.Visibility = RightResizeGrip.Visibility = _state.RightSidebarVisible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ResizeGrip_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not UIElement element) return; element.CapturePointer(e.Pointer); _resizeStart = e.GetCurrentPoint(WorkspaceGrid).Position; _resizingLeft = ReferenceEquals(sender, LeftResizeGrip); _resizingRight = ReferenceEquals(sender, RightResizeGrip); _resizeWidth = _resizingLeft ? LeftColumn.ActualWidth : RightColumn.ActualWidth; e.Handled = true;
    }

    private void ResizeGrip_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_resizingLeft && !_resizingRight) return; var now = e.GetCurrentPoint(WorkspaceGrid).Position; if (_resizingLeft) LeftColumn.Width = new GridLength(Math.Clamp(_resizeWidth + now.X - _resizeStart.X, 160, 360)); else RightColumn.Width = new GridLength(Math.Clamp(_resizeWidth - (now.X - _resizeStart.X), 280, 520)); e.Handled = true;
    }

    private void ResizeGrip_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (sender is UIElement element) element.ReleasePointerCapture(e.Pointer); _resizingLeft = _resizingRight = false; _state = CaptureState(); NotifyStateChanged(); e.Handled = true;
    }

    private void RestoreWindowPlacement()
    {
        try
        {
            AppWindow.Resize(new SizeInt32(Math.Max(720, (int)_state.Width), Math.Max(480, (int)_state.Height)));
            if (_state.X is { } x && _state.Y is { } y) AppWindow.Move(new PointInt32(x, y));
            if (_state.Maximized && AppWindow.Presenter is OverlappedPresenter presenter) presenter.Maximize();
        }
        catch { }
    }

    private void TryApplyBackdrop()
    {
        try { SystemBackdrop = new MicaBackdrop(); } catch { }
    }

    private static bool IsGitRoot(string root)
    {
        var dotGit = Path.Combine(root, ".git");
        return Directory.Exists(dotGit) || File.Exists(dotGit);
    }

    private void NotifyStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
    private void ShowInfo(string message) { GlobalInfoBar.Severity = InfoBarSeverity.Informational; GlobalInfoBar.Title = message; GlobalInfoBar.Message = string.Empty; GlobalInfoBar.IsOpen = true; }
    private void ShowError(string title, string message) { _services.LogError(title, message); GlobalInfoBar.Severity = InfoBarSeverity.Error; GlobalInfoBar.Title = title; GlobalInfoBar.Message = message; GlobalInfoBar.IsOpen = true; }

    private sealed record ProjectListItem(Guid Id, string Title, string Subtitle);
    private sealed record BranchListItem(GitLocalBranch Branch)
    {
        public override string ToString() => $"{(Branch.IsCurrent ? "✓ " : "  ")}{Branch.Name}{(Branch.IsDefault ? "   default" : string.Empty)}";
    }
}
