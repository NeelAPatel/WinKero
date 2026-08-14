using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using WinKero.App.Controls;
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
    private readonly TextBlock _session = new() { FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock _pid = new() { FontSize = 10, Opacity = 0.6 };
    private readonly TextBlock _currentDirectory = new() { FontSize = 10, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
    private readonly TextBlock _projectDirectory = new() { FontSize = 10, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
    private readonly StackPanel _processes = new() { Spacing = 3 };
    private readonly StackPanel _ports = new() { Spacing = 3 };
    private DispatcherQueueTimer? _timer;
    private bool _disposed;

    public InfoPanel(AppServices services, ProjectState? project, PaneWorkspaceControl? workspace, Action<string, string> showError)
    {
        _services = services; _project = project; _workspace = workspace; _showError = showError; BuildUi(); Loaded += OnLoaded; Unloaded += OnUnloaded;
    }

    private void BuildUi()
    {
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; var body = new StackPanel { Padding = new Thickness(10, 7, 10, 14), Spacing = 12 };
        var header = Section("Session"); header.Children.Add(_session); header.Children.Add(_pid); body.Children.Add(header);
        var directory = Section("Directories"); directory.Children.Add(new TextBlock { Text = "Current Directory", FontSize = 10, Opacity = 0.55 }); directory.Children.Add(_currentDirectory); directory.Children.Add(new TextBlock { Text = "Project Directory", FontSize = 10, Opacity = 0.55, Margin = new Thickness(0, 5, 0, 0) }); directory.Children.Add(_projectDirectory);
        var quick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
        var explorer = new Button { Content = "Explorer", Padding = new Thickness(7, 3, 7, 3) }; explorer.Click += (_, _) => OpenExplorer(); quick.Children.Add(explorer);
        var code = new Button { Content = "VS Code", Padding = new Thickness(7, 3, 7, 3), IsEnabled = FindOnPath("code.cmd") is not null || FindOnPath("code.exe") is not null }; code.Click += (_, _) => OpenVsCode(); quick.Children.Add(code);
        var copy = new Button { Content = "Copy", Padding = new Thickness(7, 3, 7, 3) }; copy.Click += (_, _) => Copy(_project?.ResolvedDirectory ?? _project?.PinnedDirectory ?? string.Empty); quick.Children.Add(copy); directory.Children.Add(quick); body.Children.Add(directory);
        var process = Section("Processes"); process.Children.Add(_processes); body.Children.Add(process); var ports = Section("Ports"); ports.Children.Add(_ports); body.Children.Add(ports); scroll.Content = body; Content = scroll;
    }

    private static StackPanel Section(string title)
    {
        var p = new StackPanel { Spacing = 4 }; p.Children.Add(new TextBlock { Text = title, FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Opacity = 0.8 }); return p;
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
        var grid = new Grid { Padding = new Thickness(3, 3, 0, 3) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { Spacing = 1 }; text.Children.Add(new TextBlock { Text = process.Name, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis }); text.Children.Add(new TextBlock { Text = $"PID {process.ProcessId} · {(process.CpuPercent is { } c ? c.ToString("0.0") + "%" : "—")} CPU · {FormatBytes(process.WorkingSetBytes)}", FontSize = 9, Opacity = 0.55 }); grid.Children.Add(text);
        var menu = new DropDownButton { Content = new SymbolIcon(Symbol.More), Padding = new Thickness(5, 2, 5, 2), MinWidth = 25, MinHeight = 24 }; var flyout = new MenuFlyout(); var terminate = new MenuFlyoutItem { Text = "Terminate" }; terminate.Click += async (_, _) => { if (!await _services.Processes.TerminateAsync(process.ProcessId, false)) _showError("Process did not exit", "The process did not respond to a graceful close. Use Force Kill if appropriate."); }; flyout.Items.Add(terminate); var kill = new MenuFlyoutItem { Text = "Force Kill" }; kill.Click += async (_, _) => await _services.Processes.TerminateAsync(process.ProcessId, true); flyout.Items.Add(kill); var copyPid = new MenuFlyoutItem { Text = "Copy PID" }; copyPid.Click += (_, _) => Copy(process.ProcessId.ToString()); flyout.Items.Add(copyPid); if (process.ExecutablePath is { } path) { var copyPath = new MenuFlyoutItem { Text = "Copy Executable Path" }; copyPath.Click += (_, _) => Copy(path); flyout.Items.Add(copyPath); } menu.Flyout = flyout; Grid.SetColumn(menu, 1); grid.Children.Add(menu); return grid;
    }

    private FrameworkElement PortRow(ListeningPortInfo port)
    {
        var button = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(5, 4, 5, 4), Content = new TextBlock { Text = $"{port.Port}  ·  PID {port.ProcessId}", FontSize = 10 } }; button.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(port.LocalhostUri.AbsoluteUri) { UseShellExecute = true }); } catch (Exception ex) { _showError("Could not open localhost", ex.Message); } }; var menu = new MenuFlyout(); var copy = new MenuFlyoutItem { Text = "Copy URL" }; copy.Click += (_, _) => Copy(port.LocalhostUri.AbsoluteUri); menu.Items.Add(copy); var kill = new MenuFlyoutItem { Text = "Kill Process" }; kill.Click += async (_, _) => await _services.Processes.TerminateAsync(port.ProcessId, true); menu.Items.Add(kill); button.ContextFlyout = menu; return button;
    }

    private void OpenExplorer() { var path = _project?.ResolvedDirectory ?? _project?.PinnedDirectory; if (path is null) return; try { Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true }); } catch (Exception ex) { _showError("Could not open Explorer", ex.Message); } }
    private void OpenVsCode() { var path = _project?.ResolvedDirectory ?? _project?.PinnedDirectory; if (path is null) return; var code = FindOnPath("code.cmd") ?? FindOnPath("code.exe"); if (code is null) return; try { var psi = new ProcessStartInfo(code) { UseShellExecute = false }; psi.ArgumentList.Add(path); Process.Start(psi); } catch (Exception ex) { _showError("Could not open VS Code", ex.Message); } }
    private static string? FindOnPath(string name) { foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) { try { var p = Path.Combine(dir.Trim('"'), name); if (File.Exists(p)) return p; } catch { } } return null; }
    private static TextBlock Empty(string text) => new() { Text = text, FontSize = 10, Opacity = 0.5, Margin = new Thickness(3, 4, 0, 4) };
    private static string FormatBytes(long bytes) => bytes >= 1024 * 1024 * 1024 ? $"{bytes / 1024d / 1024d / 1024d:0.0} GB" : bytes >= 1024 * 1024 ? $"{bytes / 1024d / 1024d:0} MB" : $"{bytes / 1024d:0} KB";
    private static void Copy(string value) { if (string.IsNullOrEmpty(value)) return; var data = new DataPackage(); data.SetText(value); Clipboard.SetContent(data); }
    public void Dispose() { if (_disposed) return; _disposed = true; _timer?.Stop(); if (_timer is not null) _timer.Tick -= Timer_Tick; GC.SuppressFinalize(this); }
}
