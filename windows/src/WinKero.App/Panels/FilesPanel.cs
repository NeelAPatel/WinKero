using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.VisualBasic.FileIO;
using Windows.ApplicationModel.DataTransfer;
using WinKero.App.Controls;
using WinKero.App.Services;
using WinKero.Core.Files;
using WinKero.Core.Git;
using WinKero.Core.Models;

namespace WinKero.App.Panels;

public sealed class FilesPanel : UserControl, IRefreshablePanel, IDisposable
{
    private readonly AppServices _services;
    private readonly ProjectState? _project;
    private readonly Action<string> _open;
    private readonly Action<string> _openSide;
    private readonly Func<string, Task>? _cdHere;
    private readonly Action<string, string>? _renamed;
    private readonly Action<string, string> _showError;
    private readonly TreeView _tree = new() { SelectionMode = TreeViewSelectionMode.Single };
    private readonly AutoSuggestBox _filter = new() { PlaceholderText = "Filter files", QueryIcon = new SymbolIcon(Symbol.Find) };
    private readonly TextBlock _pathText = new() { FontSize = 10, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis };
    private FileTreeNode? _snapshot;
    private FileWatchService? _watcher;
    private CancellationTokenSource? _refreshCts;
    private bool _disposed;

    public FilesPanel(AppServices services, ProjectState? project, Action<string> open, Action<string> openSide, Func<string, Task>? cdHere, Action<string, string>? renamed, Action<string, string> showError)
    {
        _services = services; _project = project; _open = open; _openSide = openSide; _cdHere = cdHere; _renamed = renamed; _showError = showError; BuildUi();
    }

    private void BuildUi()
    {
        var root = new Grid { Padding = new Thickness(8, 5, 8, 8) }; root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var header = new Grid(); header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var names = new StackPanel { Spacing = 1 }; names.Children.Add(new TextBlock { Text = _project?.DisplayTitle ?? "Files", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 12 }); names.Children.Add(_pathText); header.Children.Add(names);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var newFile = Small(Symbol.Page2, "New file"); newFile.Click += async (_, _) => await CreateAsync(folder: false); actions.Children.Add(newFile);
        var newFolder = Small(Symbol.NewFolder, "New folder"); newFolder.Click += async (_, _) => await CreateAsync(folder: true); actions.Children.Add(newFolder);
        var refresh = Small(Symbol.Refresh, "Refresh"); refresh.Click += async (_, _) => await RefreshAsync(); actions.Children.Add(refresh); Grid.SetColumn(actions, 1); header.Children.Add(actions); root.Children.Add(header);
        _filter.Margin = new Thickness(0, 7, 0, 5); _filter.TextChanged += (_, e) => { if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput) RebuildTree(_filter.Text); }; Grid.SetRow(_filter, 1); root.Children.Add(_filter);
        _tree.ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
    <ContentPresenter Content="{Binding Content}" />
</DataTemplate>
""");

        _tree.ItemInvoked += Tree_ItemInvoked;
        Grid.SetRow(_tree, 2);
        root.Children.Add(_tree);
        Content = root;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed) return;
        var root = _project?.ResolvedDirectory ?? _project?.PinnedDirectory;
        _pathText.Text = root ?? "No project directory";
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) { _tree.RootNodes.Clear(); return; }
        _refreshCts?.Cancel(); _refreshCts?.Dispose(); _refreshCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); var ct = _refreshCts.Token;
        try
        {
            GitStatusSnapshot? git = null; if (IsGitRoot(root)) try { git = await _services.Git.GetStatusAsync(root, ct); } catch { }
            _snapshot = await FileTreeService.BuildSnapshotAsync(root, git, ct); RebuildTree(_filter.Text);
            if (_watcher is null) { _watcher = new FileWatchService(root, TimeSpan.FromMilliseconds(240)); _watcher.Changed += Watcher_Changed; }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _showError("Could not refresh files", ex.Message); }
    }

    private async void Watcher_Changed(object? sender, IReadOnlyList<string> paths)
    {
        if (_disposed) return; await DispatcherQueue.EnqueueAsync(async () => await RefreshAsync());
    }

    private void RebuildTree(string? filter)
    {
        _tree.RootNodes.Clear(); if (_snapshot is null) return;
        foreach (var child in _snapshot.Children) if (BuildNode(child, filter) is { } node) _tree.RootNodes.Add(node);
    }

    private TreeViewNode? BuildNode(FileTreeNode model, string? filter)
    {
        var children = model.Children.Select(c => BuildNode(c, filter)).Where(n => n is not null).Cast<TreeViewNode>().ToList();
        var matches = string.IsNullOrWhiteSpace(filter) || model.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || model.RelativePath.Contains(filter, StringComparison.OrdinalIgnoreCase);
        if (!matches && children.Count == 0) return null;
        var node = new TreeViewNode { Content = BuildRow(model), IsExpanded = !string.IsNullOrWhiteSpace(filter) && children.Count > 0, HasUnrealizedChildren = false };
        foreach (var child in children) node.Children.Add(child); return node;
    }

    private FrameworkElement BuildRow(FileTreeNode model)
    {
        var grid = new Grid { Tag = model, Padding = new Thickness(1, 2, 1, 2) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new FontIcon { Glyph = model.IsDirectory ? "\uE8B7" : FileGlyph(model.Name), FontSize = 12, Margin = new Thickness(0, 0, 6, 0), Opacity = model.GitState == FileGitState.Ignored ? 0.45 : 0.9 });
        var name = new TextBlock { Text = model.Name, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = model.GitState == FileGitState.Ignored ? 0.5 : 1 }; Grid.SetColumn(name, 1); grid.Children.Add(name);
        var badge = new TextBlock { Text = GitBadge(model.GitState), FontSize = 10, Opacity = 0.75, Margin = new Thickness(5, 0, 2, 0) }; ToolTipService.SetToolTip(badge, model.GitState.ToString()); Grid.SetColumn(badge, 2); grid.Children.Add(badge); grid.ContextFlyout = BuildContextMenu(model); return grid;
    }

    private MenuFlyout BuildContextMenu(FileTreeNode item)
    {
        var menu = new MenuFlyout();
        void Add(string text, Action action, bool enabled = true) { var m = new MenuFlyoutItem { Text = text, IsEnabled = enabled }; m.Click += (_, _) => action(); menu.Items.Add(m); }
        if (!item.IsDirectory) { Add("Open", () => _open(item.FullPath)); Add("Open to the Side", () => _openSide(item.FullPath)); Add("Open in Default App", () => OpenDefault(item.FullPath)); }
        Add("Reveal in Explorer", () => Reveal(item.FullPath)); Add("Copy Path", () => Copy(item.FullPath));
        if (item.IsDirectory && _cdHere is not null) Add("cd Here", () => _ = _cdHere(item.FullPath));
        menu.Items.Add(new MenuFlyoutSeparator());
        if (item.IsDirectory) { Add("New File…", () => _ = CreateAsync(false, item.FullPath)); Add("New Folder…", () => _ = CreateAsync(true, item.FullPath)); }
        Add("Rename…", () => _ = RenameAsync(item)); Add("Move to Recycle Bin", () => _ = RecycleAsync(item)); return menu;
    }

    private void Tree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is TreeViewNode { Content: FrameworkElement { Tag: FileTreeNode item } } && !item.IsDirectory) _open(item.FullPath);
    }

    private async Task CreateAsync(bool folder, string? parent = null)
    {
        var root = parent ?? _project?.ResolvedDirectory ?? _project?.PinnedDirectory; if (string.IsNullOrWhiteSpace(root)) return;
        var box = new TextBox { PlaceholderText = folder ? "Folder name" : "File name", MinWidth = 300 }; var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = folder ? "New Folder" : "New File", Content = box, PrimaryButtonText = "Create", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || string.IsNullOrWhiteSpace(box.Text)) return;
        try { var path = Path.GetFullPath(Path.Combine(root, box.Text)); EnsureInsideProject(path); if (folder) Directory.CreateDirectory(path); else { Directory.CreateDirectory(Path.GetDirectoryName(path)!); using var _ = File.Create(path); _open(path); } await RefreshAsync(); } catch (Exception ex) { _showError("Could not create item", ex.Message); }
    }

    private async Task RenameAsync(FileTreeNode item)
    {
        var box = new TextBox { Text = item.Name, MinWidth = 300, SelectionStart = 0, SelectionLength = item.Name.Length }; var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Rename", Content = box, PrimaryButtonText = "Rename", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || string.IsNullOrWhiteSpace(box.Text) || box.Text == item.Name) return;
        try { var target = Path.Combine(Path.GetDirectoryName(item.FullPath)!, box.Text); EnsureInsideProject(target); if (item.IsDirectory) Directory.Move(item.FullPath, target); else File.Move(item.FullPath, target); _renamed?.Invoke(item.FullPath, target); await RefreshAsync(); } catch (Exception ex) { _showError("Could not rename item", ex.Message); }
    }

    private async Task RecycleAsync(FileTreeNode item)
    {
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = $"Move '{item.Name}' to Recycle Bin?", Content = "This removes the item from the project but keeps it recoverable from the Windows Recycle Bin.", PrimaryButtonText = "Move to Recycle Bin", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try { if (item.IsDirectory) FileSystem.DeleteDirectory(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); else FileSystem.DeleteFile(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); await RefreshAsync(); } catch (Exception ex) { _showError("Could not move item to Recycle Bin", ex.Message); }
    }

    private void EnsureInsideProject(string path)
    {
        var root = Path.GetFullPath(_project?.ResolvedDirectory ?? _project?.PinnedDirectory ?? throw new InvalidOperationException("Project directory is unavailable.")); var full = Path.GetFullPath(path); if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && !string.Equals(full, root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Path escapes the project directory.");
    }

    private static bool IsGitRoot(string root) => Directory.Exists(Path.Combine(root, ".git")) || File.Exists(Path.Combine(root, ".git"));
    private static Button Small(Symbol symbol, string tip) { var b = new Button { Content = new SymbolIcon(symbol), Padding = new Thickness(6, 3, 6, 3), MinWidth = 28, MinHeight = 28 }; ToolTipService.SetToolTip(b, tip); return b; }
    private static string FileGlyph(string name) => Path.GetExtension(name).ToLowerInvariant() switch { ".cs" or ".xaml" or ".cpp" or ".h" => "\uE943", ".json" or ".yaml" or ".yml" or ".toml" => "\uE8A5", ".md" => "\uE8A5", ".png" or ".jpg" or ".jpeg" or ".webp" => "\uEB9F", _ => "\uE8A5" };
    private static string GitBadge(FileGitState state) => state switch { FileGitState.Modified => "M", FileGitState.Staged => "S", FileGitState.Untracked => "U", FileGitState.Conflict => "!", FileGitState.Ignored => "I", FileGitState.Mixed => "±", _ => "" };
    private void OpenDefault(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) { _showError("Could not open file", ex.Message); } }
    private void Reveal(string path) { try { var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false }; psi.ArgumentList.Add("/select,"); psi.ArgumentList.Add(path); Process.Start(psi); } catch (Exception ex) { _showError("Could not reveal in Explorer", ex.Message); } }
    private static void Copy(string value) { var data = new DataPackage(); data.SetText(value); Clipboard.SetContent(data); }

    public void Dispose() { if (_disposed) return; _disposed = true; _refreshCts?.Cancel(); _refreshCts?.Dispose(); if (_watcher is not null) { _watcher.Changed -= Watcher_Changed; _ = _watcher.DisposeAsync(); } GC.SuppressFinalize(this); }
}
