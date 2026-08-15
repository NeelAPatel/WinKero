using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using WinKero.App.Controls;
using WinKero.App.DesignSystem;
using WinKero.App.Services;
using WinKero.Core.Models;
using WinKero.Terminal.Native;

namespace WinKero.App.Panels;

public sealed class InfoPanel : UserControl, IRefreshablePanel, IDisposable
{
    private readonly AppServices _services;
    private readonly ProjectState? _project;
    private readonly PaneWorkspaceControl? _workspace;
    private readonly Action<string, string> _showError;
    private readonly TextBlock _session = new();
    private readonly TextBlock _pid = new() { Opacity = 0.6 };
    private readonly TextBlock _currentDirectory = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
    private readonly TextBlock _projectDirectory = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
    private readonly StackPanel _processes = new();
    private readonly StackPanel _ports = new();
    private DispatcherQueueTimer? _timer;
    private bool _disposed;

    public InfoPanel(AppServices services, ProjectState? project, PaneWorkspaceControl? workspace, Action<string, string> showError)
    {
        _services = services; _project = project; _workspace = workspace; _showError = showError; BuildUi(); Loaded += OnLoaded; Unloaded += OnUnloaded;
    }

    private void BuildUi()
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        _processes.Spacing = legacy ? 3 : WinKeroUi.SpaceXs;
        _ports.Spacing = legacy ? 3 : WinKeroUi.SpaceXs;

        WinKeroUi.ApplyTextRole(_session, _services.Settings, WinKeroTextRole.BodyStrong, legacyFontSize: 12, legacySemiBold: true);
        WinKeroUi.ApplyTextRole(_pid, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 10);
        WinKeroUi.ApplyTextRole(_currentDirectory, _services.Settings, WinKeroTextRole.Body, legacyFontSize: 10);
        WinKeroUi.ApplyTextRole(_projectDirectory, _services.Settings, WinKeroTextRole.Body, legacyFontSize: 10);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var body = new StackPanel
        {
            Padding = legacy ? new Thickness(10, 7, 10, 14) : new Thickness(WinKeroUi.SpaceM, WinKeroUi.SpaceS, WinKeroUi.SpaceM, WinKeroUi.SpaceL),
            Spacing = legacy ? 12 : WinKeroUi.SpaceL
        };

        var header = Section("Session");
        header.Children.Add(_session);
        header.Children.Add(_pid);
        body.Children.Add(header);

        var directory = Section("Directories");
        var currentLabel = new TextBlock { Text = "Current Directory", Opacity = 0.55 };
        WinKeroUi.ApplyTextRole(currentLabel, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 10);
        directory.Children.Add(currentLabel);
        directory.Children.Add(_currentDirectory);

        var projectLabel = new TextBlock
        {
            Text = "Project Directory",
            Opacity = 0.55,
            Margin = new Thickness(0, legacy ? 5 : WinKeroUi.SpaceS, 0, 0)
        };
        WinKeroUi.ApplyTextRole(projectLabel, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 10);
        directory.Children.Add(projectLabel);
        directory.Children.Add(_projectDirectory);

        var quick = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = legacy ? 4 : WinKeroUi.SpaceS,
            Margin = new Thickness(0, legacy ? 4 : WinKeroUi.SpaceS, 0, 0)
        };
        var explorer = new Button { Content = "Explorer" };
        var code = new Button { Content = "VS Code", IsEnabled = FindOnPath("code.cmd") is not null || FindOnPath("code.exe") is not null };
        var copy = new Button { Content = "Copy" };
        if (legacy)
        {
            explorer.Padding = new Thickness(7, 3, 7, 3);
            code.Padding = new Thickness(7, 3, 7, 3);
            copy.Padding = new Thickness(7, 3, 7, 3);
        }
        explorer.Click += (_, _) => OpenExplorer();
        code.Click += (_, _) => OpenVsCode();
        copy.Click += (_, _) => Copy(_project?.ResolvedDirectory ?? _project?.PinnedDirectory ?? string.Empty);
        quick.Children.Add(explorer);
        quick.Children.Add(code);
        quick.Children.Add(copy);
        directory.Children.Add(quick);
        body.Children.Add(directory);

        var process = Section("Processes");
        process.Children.Add(_processes);
        body.Children.Add(process);
        var ports = Section("Ports");
        ports.Children.Add(_ports);
        body.Children.Add(ports);

        scroll.Content = body;
        Content = scroll;
    }

    private StackPanel Section(string title)
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        var panel = new StackPanel { Spacing = legacy ? 4 : WinKeroUi.SpaceXs };
        var heading = new TextBlock { Text = title, Opacity = legacy ? 0.8 : 1 };
        WinKeroUi.ApplyTextRole(heading, _services.Settings, WinKeroTextRole.BodyStrong, legacyFontSize: 11, legacySemiBold: true);
        panel.Children.Add(heading);
        return panel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _timer ??= DispatcherQueue.CreateTimer(); _timer.Interval = TimeSpan.FromSeconds(1.5); _timer.Tick -= Timer_Tick; _timer.Tick += Timer_Tick; _timer.Start(); _ = RefreshAsync();
    }
    private void OnUnloaded(object sender, RoutedEventArgs e) => _timer?.Stop();
    private async void Timer_Tick(DispatcherQueueTimer sender, object args) => await RefreshAsync();

    public Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed) return Task.CompletedTask;
        try
        {
            var rootPid = _workspace?.FocusedTerminalProcessId; var current = _workspace?.FocusedTerminalCurrentDirectory ?? _project?.ResolvedDirectory ?? _project?.PinnedDirectory;
            _session.Text = _workspace?.FocusedTerminalDisplayTitle ?? "No focused terminal"; _pid.Text = rootPid is null ? "" : $"PID {rootPid}"; _currentDirectory.Text = current ?? "Unknown"; _projectDirectory.Text = (_project?.ResolvedDirectory ?? _project?.PinnedDirectory ?? "Not set") + (_project?.DirectoryMode == ProjectDirectoryMode.Automatic ? "  (AUTO)" : "");
            _processes.Children.Clear(); _ports.Children.Clear();
            if (rootPid is not { } pid) { _processes.Children.Add(Empty("No running processes")); _ports.Children.Add(Empty("No listening ports")); return Task.CompletedTask; }
            var processes = _services.Processes.GetDescendants(pid); foreach (var process in processes) _processes.Children.Add(ProcessRow(process)); if (processes.Count == 0) _processes.Children.Add(Empty("No running processes"));
            var allPids = processes.Select(p => p.ProcessId).Append(pid); var ports = WindowsPortInspectionService.GetListeningPorts(allPids); foreach (var port in ports) _ports.Children.Add(PortRow(port)); if (ports.Count == 0) _ports.Children.Add(Empty("No listening ports"));
        }
        catch (Exception ex) { _showError("Could not inspect terminal session", ex.Message); }
        return Task.CompletedTask;
    }

    private FrameworkElement ProcessRow(TerminalProcessInfo process)
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        var grid = new Grid { Padding = legacy ? new Thickness(3, 3, 0, 3) : new Thickness(WinKeroUi.SpaceXs, WinKeroUi.SpaceXs, 0, WinKeroUi.SpaceXs) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = new StackPanel { Spacing = legacy ? 1 : 0 };
        var name = new TextBlock { Text = process.Name, TextTrimming = TextTrimming.CharacterEllipsis };
        WinKeroUi.ApplyTextRole(name, _services.Settings, WinKeroTextRole.Body, legacyFontSize: 10);
        var meta = new TextBlock
        {
            Text = $"PID {process.ProcessId} · {(process.CpuPercent is { } c ? c.ToString("0.0") + "%" : "—")} CPU · {FormatBytes(process.WorkingSetBytes)}",
            Opacity = 0.55
        };
        WinKeroUi.ApplyTextRole(meta, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 9);
        text.Children.Add(name);
        text.Children.Add(meta);
        grid.Children.Add(text);

        var menu = new DropDownButton { Content = new SymbolIcon(Symbol.More) };
        WinKeroUi.ConfigureDropDownButton(menu, _services.Settings, 25, 24, new Thickness(5, 2, 5, 2));
        var flyout = new MenuFlyout();
        var terminate = new MenuFlyoutItem { Text = "Terminate" };
        terminate.Click += async (_, _) => { if (!await _services.Processes.TerminateAsync(process.ProcessId, false)) _showError("Process did not exit", "The process did not respond to a graceful close. Use Force Kill if appropriate."); };
        flyout.Items.Add(terminate);
        var kill = new MenuFlyoutItem { Text = "Force Kill" };
        kill.Click += async (_, _) => await _services.Processes.TerminateAsync(process.ProcessId, true);
        flyout.Items.Add(kill);
        var copyPid = new MenuFlyoutItem { Text = "Copy PID" };
        copyPid.Click += (_, _) => Copy(process.ProcessId.ToString());
        flyout.Items.Add(copyPid);
        if (process.ExecutablePath is { } path)
        {
            var copyPath = new MenuFlyoutItem { Text = "Copy Executable Path" };
            copyPath.Click += (_, _) => Copy(path);
            flyout.Items.Add(copyPath);
        }
        menu.Flyout = flyout;
        Grid.SetColumn(menu, 1);
        grid.Children.Add(menu);
        return grid;
    }

    private FrameworkElement PortRow(ListeningPortInfo port)
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        var label = new TextBlock { Text = $"{port.Port}  ·  PID {port.ProcessId}" };
        WinKeroUi.ApplyTextRole(label, _services.Settings, WinKeroTextRole.Body, legacyFontSize: 10);
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Content = label
        };
        WinKeroUi.ConfigureRowButton(button, _services.Settings, new Thickness(5, 4, 5, 4));
        button.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(port.LocalhostUri.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) { _showError("Could not open localhost", ex.Message); }
        };
        var menu = new MenuFlyout();
        var copy = new MenuFlyoutItem { Text = "Copy URL" };
        copy.Click += (_, _) => Copy(port.LocalhostUri.AbsoluteUri);
        menu.Items.Add(copy);
        var kill = new MenuFlyoutItem { Text = "Kill Process" };
        kill.Click += async (_, _) => await _services.Processes.TerminateAsync(port.ProcessId, true);
        menu.Items.Add(kill);
        button.ContextFlyout = menu;
        return button;
    }

    private void OpenExplorer() { var path = _project?.ResolvedDirectory ?? _project?.PinnedDirectory; if (path is null) return; try { Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true }); } catch (Exception ex) { _showError("Could not open Explorer", ex.Message); } }
    private void OpenVsCode() { var path = _project?.ResolvedDirectory ?? _project?.PinnedDirectory; if (path is null) return; var code = FindOnPath("code.cmd") ?? FindOnPath("code.exe"); if (code is null) return; try { var psi = new ProcessStartInfo(code) { UseShellExecute = false }; psi.ArgumentList.Add(path); Process.Start(psi); } catch (Exception ex) { _showError("Could not open VS Code", ex.Message); } }
    private static string? FindOnPath(string name) { foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) { try { var p = Path.Combine(dir.Trim('"'), name); if (File.Exists(p)) return p; } catch { } } return null; }
    private TextBlock Empty(string text)
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        var block = new TextBlock { Text = text, Opacity = 0.5, Margin = legacy ? new Thickness(3, 4, 0, 4) : new Thickness(WinKeroUi.SpaceXs, WinKeroUi.SpaceXs, 0, WinKeroUi.SpaceXs) };
        WinKeroUi.ApplyTextRole(block, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 10);
        return block;
    }
    private static string FormatBytes(long bytes) => bytes >= 1024 * 1024 * 1024 ? $"{bytes / 1024d / 1024d / 1024d:0.0} GB" : bytes >= 1024 * 1024 ? $"{bytes / 1024d / 1024d:0} MB" : $"{bytes / 1024d:0} KB";
    private static void Copy(string value) { if (string.IsNullOrEmpty(value)) return; var data = new DataPackage(); data.SetText(value); Clipboard.SetContent(data); }
    public void Dispose() { if (_disposed) return; _disposed = true; _timer?.Stop(); if (_timer is not null) _timer.Tick -= Timer_Tick; GC.SuppressFinalize(this); }
}
