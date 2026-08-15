using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.VisualBasic.FileIO;
using Windows.ApplicationModel.DataTransfer;
using WinKero.App.Controls;
using WinKero.App.DesignSystem;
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
    private readonly Action<string, string>? _renamed;
    private readonly Action<string, string> _showError;
    private readonly SolidColorBrush _addedBrush = new(Colors.LightGreen);
    private readonly SolidColorBrush _modifiedBrush = new(Colors.Gold);
    private readonly SolidColorBrush _deletedBrush = new(Colors.IndianRed);
    private readonly SolidColorBrush _conflictBrush = new(Colors.OrangeRed);

    private readonly TreeView _tree = new() { SelectionMode = TreeViewSelectionMode.Single };
    private readonly TextBlock _pathText = new() { Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Dictionary<string, TreeViewNode> _nodesByRelative = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _loadedDirectories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _loadingDirectories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ignoredPaths = new(StringComparer.OrdinalIgnoreCase);

    private FileTreeGitIndex _gitIndex = FileTreeGitIndex.Empty;
    private FileWatchService? _watcher;
    private CancellationTokenSource? _refreshCts;
    private CancellationTokenSource? _watchRefreshCts;
    private string? _root;
    private bool _isGitRepository;
    private bool _disposed;

    public FilesPanel(
        AppServices services,
        ProjectState? project,
        Action<string> open,
        Action<string> openSide,
        Func<string, Task>? cdHere,
        Action<string, string>? renamed,
        Action<string, string> showError)
    {
        _services = services;
        _project = project;
        _open = open;
        _ = openSide; // Kept in the constructor for MainWindow source compatibility.
        _ = cdHere;   // The lightweight tree no longer exposes a "cd Here" action.
        _renamed = renamed;
        _showError = showError;
        BuildUi();
    }

    private void BuildUi()
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        WinKeroUi.ApplyTextRole(_pathText, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 10);

        var root = new Grid
        {
            Padding = legacy ? new Thickness(8, 5, 8, 8) : new Thickness(WinKeroUi.SpaceM, WinKeroUi.SpaceS, WinKeroUi.SpaceM, WinKeroUi.SpaceM)
        };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid { ColumnSpacing = legacy ? 0 : WinKeroUi.SpaceXs };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var names = new StackPanel { Spacing = legacy ? 1 : 0 };
        var title = new TextBlock { Text = _project?.DisplayTitle ?? "Files" };
        WinKeroUi.ApplyTextRole(title, _services.Settings, WinKeroTextRole.BodyStrong, legacyFontSize: 12, legacySemiBold: true);
        names.Children.Add(title);
        names.Children.Add(_pathText);
        header.Children.Add(names);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = legacy ? 0 : WinKeroUi.SpaceXs };
        var newFile = Small(Symbol.Page2, "New file");
        newFile.Click += async (_, _) => await CreateAsync(folder: false);
        actions.Children.Add(newFile);
        var newFolder = Small(Symbol.NewFolder, "New folder");
        newFolder.Click += async (_, _) => await CreateAsync(folder: true);
        actions.Children.Add(newFolder);
        var refresh = Small(Symbol.Refresh, "Refresh files");
        refresh.Click += async (_, _) => await RefreshAsync();
        actions.Children.Add(refresh);
        Grid.SetColumn(actions, 1);
        header.Children.Add(actions);
        root.Children.Add(header);

        _tree.ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
    <ContentPresenter Content="{Binding Content}" />
</DataTemplate>
""");
        ScrollViewer.SetHorizontalScrollBarVisibility(_tree, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollMode(_tree, ScrollMode.Enabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_tree, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollMode(_tree, ScrollMode.Enabled);

        _tree.Expanding += Tree_Expanding;
        _tree.ItemInvoked += Tree_ItemInvoked;
        _tree.RightTapped += Tree_RightTapped;
        Grid.SetRow(_tree, 1);
        root.Children.Add(_tree);
        Content = root;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed) return;

        _root = _project?.ResolvedDirectory ?? _project?.PinnedDirectory;
        _pathText.Text = _root ?? "No project directory";
        if (string.IsNullOrWhiteSpace(_root) || !Directory.Exists(_root))
        {
            ClearTree();
            return;
        }

        _refreshCts?.Cancel();
        _refreshCts?.Dispose();
        _refreshCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ct = _refreshCts.Token;

        try
        {
            _root = Path.GetFullPath(_root);
            _isGitRepository = IsGitRoot(_root);
            _gitIndex = FileTreeGitIndex.Empty;
            _ignoredPaths.Clear();

            // Make the tree useful immediately. Git decoration is deliberately
            // a second phase so a slow repository never blocks root rendering.
            ClearTree();
            _loadedDirectories.Add(string.Empty);
            await ReconcileDirectoryAsync(string.Empty, ct, decorateIgnored: false);
            EnsureWatcher(_root);

            if (_isGitRepository)
            {
                var git = await TryGetGitStatusAsync(_root, ct);
                _gitIndex = FileTreeService.CreateGitIndex(git);
                await ReconcileDirectoryAsync(string.Empty, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _showError("Could not refresh files", ex.Message); }
    }

    private async void Tree_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (_disposed || _root is null) return;
        var model = ModelOf(args.Node);
        if (model is null || !model.IsDirectory || model.IsReparsePoint) return;
        var relative = model.RelativePath;
        if (_loadedDirectories.Contains(relative) || !_loadingDirectories.Add(relative)) return;

        try
        {
            await ReconcileDirectoryAsync(relative, _refreshCts?.Token ?? CancellationToken.None);
            _loadedDirectories.Add(relative);
            args.Node.HasUnrealizedChildren = false;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
        {
            args.Node.Children.Clear();
            args.Node.HasUnrealizedChildren = false;
        }
        catch (Exception ex)
        {
            args.Node.Children.Clear();
            args.Node.HasUnrealizedChildren = false;
            _showError("Could not open folder", ex.Message);
        }
        finally
        {
            _loadingDirectories.Remove(relative);
        }
    }

    private void Tree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not TreeViewNode node) return;
        var item = ModelOf(node);
        if (item is { IsDirectory: false, Exists: true }) _open(item.FullPath);
    }

    private void Tree_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (FindTreeViewItem(e.OriginalSource as DependencyObject) is not { } container) return;
        var node = _tree.NodeFromContainer(container);
        var item = node is null ? null : ModelOf(node);
        if (item is null) return;

        BuildContextMenu(item).ShowAt(container);
        e.Handled = true;
    }

    private MenuFlyout BuildContextMenu(FileTreeNode item)
    {
        var menu = new MenuFlyout();

        static void Add(IList<MenuFlyoutItemBase> target, string text, Action action, bool enabled = true)
        {
            var command = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
            command.Click += (_, _) => action();
            target.Add(command);
        }

        if (!item.IsDirectory)
        {
            // WinKero's Kero-style "Open to the Side" means another workspace tab
            // alongside terminal tabs, not a split editor pane.
            Add(menu.Items, "Open to the Side", () => _open(item.FullPath), item.Exists);
            Add(menu.Items, "Open with Default App", () => OpenDefault(item.FullPath), item.Exists);
            menu.Items.Add(new MenuFlyoutSeparator());
        }

        Add(menu.Items, "Reveal in File Explorer", () => Reveal(item.FullPath), item.Exists);

        var copyPath = new MenuFlyoutSubItem { Text = "Copy Path" };
        Add(copyPath.Items, "Windows Path", () => Copy(item.FullPath));
        Add(copyPath.Items, "Git Bash Path", () => Copy(ToGitBashPath(item.FullPath)));
        Add(copyPath.Items, "WSL Path", () => Copy(ToWslPath(item.FullPath)));
        menu.Items.Add(copyPath);

        menu.Items.Add(new MenuFlyoutSeparator());
        Add(menu.Items, "Rename…", () => _ = RenameAsync(item), item.Exists);
        Add(menu.Items, "Move to Recycle Bin", () => _ = RecycleAsync(item), item.Exists);
        return menu;
    }

    private async Task ReconcileDirectoryAsync(
        string relativeDirectory,
        CancellationToken ct,
        bool decorateIgnored = true)
    {
        if (_root is null) return;
        var parentNode = relativeDirectory.Length == 0 ? null : _nodesByRelative.GetValueOrDefault(relativeDirectory);
        if (relativeDirectory.Length > 0 && parentNode is null) return;

        var directoryPath = relativeDirectory.Length == 0
            ? _root
            : Path.Combine(_root, relativeDirectory.Replace('/', Path.DirectorySeparatorChar));

        var models = await FileTreeService.EnumerateDirectoryAsync(_root, directoryPath, _gitIndex, ct);
        if (decorateIgnored) models = await DecorateIgnoredAsync(models, relativeDirectory, ct);

        IList<TreeViewNode> collection = parentNode is null ? _tree.RootNodes : parentNode.Children;
        var existing = collection
            .Select(node => (Node: node, Model: ModelOf(node)))
            .Where(pair => pair.Model is not null)
            .ToDictionary(pair => pair.Model!.RelativePath, pair => pair.Node, StringComparer.OrdinalIgnoreCase);

        var desired = new List<TreeViewNode>(models.Count);
        foreach (var model in models)
        {
            if (existing.TryGetValue(model.RelativePath, out var node))
            {
                UpdateNode(node, model);
                desired.Add(node);
                existing.Remove(model.RelativePath);
            }
            else
            {
                desired.Add(CreateNode(model));
            }
        }

        // Remove only nodes that genuinely disappeared. Do not Clear() the
        // entire TreeView collection and then re-add the same realized nodes:
        // WinUI can still have live TreeViewItem/content relationships for
        // those nodes while the collection change is being processed.
        foreach (var stale in existing.Values.ToArray())
        {
            var staleIndex = IndexOfNode(collection, stale);
            if (staleIndex >= 0)
                collection.RemoveAt(staleIndex);

            RemoveNodeIndex(stale);
        }

        // Insert only genuinely new nodes. Existing nodes stay attached to
        // their current TreeView containers, so Git decoration does not
        // detach/re-parent the whole visible tree.
        for (var targetIndex = 0; targetIndex < desired.Count; targetIndex++)
        {
            var wanted = desired[targetIndex];

            if (targetIndex < collection.Count &&
                ReferenceEquals(collection[targetIndex], wanted))
            {
                continue;
            }

            var currentIndex = IndexOfNode(collection, wanted);

            if (currentIndex >= 0)
            {
                // Existing nodes are deliberately not detached/reinserted.
                // Normal deterministic file sorting means additions/removals
                // shift them into the right place naturally.
                continue;
            }

            collection.Insert(Math.Min(targetIndex, collection.Count), wanted);
        }

        if (parentNode is not null && _loadedDirectories.Contains(relativeDirectory))
            parentNode.HasUnrealizedChildren = false;
    }

    private async Task<IReadOnlyList<FileTreeNode>> DecorateIgnoredAsync(
        IReadOnlyList<FileTreeNode> models,
        string parentRelative,
        CancellationToken ct)
    {
        if (!_isGitRepository || _root is null || models.Count == 0) return models;

        if (!IsIgnoredPath(parentRelative))
        {
            var existingPaths = models.Where(model => model.Exists).Select(model => model.RelativePath).ToArray();
            if (existingPaths.Length > 0)
            {
                try
                {
                    var ignored = await _services.Git.GetIgnoredPathsAsync(_root, existingPaths, ct);
                    foreach (var path in ignored) _ignoredPaths.Add(FileTreeService.NormalizeRelativePath(path));
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }
        }

        return models.Select(ApplyIgnoredState).ToArray();
    }

    private FileTreeNode ApplyIgnoredState(FileTreeNode model) =>
        IsIgnoredPath(model.RelativePath) ? model with { GitState = FileGitState.Ignored } : model;

    private bool IsIgnoredPath(string relativePath)
    {
        var normalized = FileTreeService.NormalizeRelativePath(relativePath);
        if (_ignoredPaths.Contains(normalized)) return true;
        var current = normalized;
        while (current.Length > 0)
        {
            var slash = current.LastIndexOf('/');
            if (slash < 0) break;
            current = current[..slash];
            if (_ignoredPaths.Contains(current)) return true;
        }
        return false;
    }

    private TreeViewNode CreateNode(FileTreeNode model)
    {
        var node = new TreeViewNode { Content = BuildRow(model) };
        node.HasUnrealizedChildren = CanExpand(model);
        _nodesByRelative[model.RelativePath] = node;
        return node;
    }

    private void UpdateNode(TreeViewNode node, FileTreeNode model)
    {
        node.Content = BuildRow(model);
        _nodesByRelative[model.RelativePath] = node;

        if (!model.IsDirectory || model.IsReparsePoint)
        {
            node.Children.Clear();
            node.HasUnrealizedChildren = false;
            _loadedDirectories.Remove(model.RelativePath);
            return;
        }

        node.HasUnrealizedChildren = _loadedDirectories.Contains(model.RelativePath)
            ? false
            : CanExpand(model);
    }

    private bool CanExpand(FileTreeNode model) =>
        model.IsDirectory && !model.IsReparsePoint && (model.Exists || _gitIndex.HasDescendants(model.RelativePath));

    private FrameworkElement BuildRow(FileTreeNode model)
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        var grid = new Grid { Tag = model, Padding = legacy ? new Thickness(1, 2, 1, 2) : new Thickness(0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var ignored = model.GitState == FileGitState.Ignored;
        var foreground = GitBrush(model.GitState);

        var icon = new FontIcon
        {
            Glyph = model.IsDirectory ? "\uE8B7" : FileGlyph(model.Name),
            Margin = new Thickness(0, 0, legacy ? 6 : WinKeroUi.SpaceS, 0),
            Opacity = ignored ? 0.4 : 0.9
        };
        if (legacy) icon.FontSize = 12;
        if (foreground is not null && !ignored) icon.Foreground = foreground;
        grid.Children.Add(icon);

        var name = new TextBlock
        {
            Text = model.Name,
            Opacity = ignored ? 0.45 : model.Exists ? 1 : 0.8,
            VerticalAlignment = VerticalAlignment.Center
        };
        WinKeroUi.ApplyTextRole(name, _services.Settings, WinKeroTextRole.Body, legacyFontSize: 11);
        if (foreground is not null && !ignored) name.Foreground = foreground;
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);

        var badgeText = GitBadge(model.GitState);
        if (badgeText.Length > 0)
        {
            var badge = new TextBlock
            {
                Text = badgeText,
                FontFamily = new FontFamily("Consolas"),
                Opacity = ignored ? 0.5 : 0.85,
                Margin = new Thickness(legacy ? 7 : WinKeroUi.SpaceS, 0, legacy ? 2 : WinKeroUi.SpaceXs, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            WinKeroUi.ApplyTextRole(badge, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 10);
            if (foreground is not null && !ignored) badge.Foreground = foreground;
            ToolTipService.SetToolTip(badge, GitStateLabel(model.GitState));
            Grid.SetColumn(badge, 2);
            grid.Children.Add(badge);
        }

        return grid;
    }

    private async void Watcher_Changed(object? sender, IReadOnlyList<string> paths)
    {
        if (_disposed) return;
        try
        {
            await DispatcherQueue.EnqueueAsync(async () => await RefreshChangedPathsAsync(paths));
        }
        catch { }
    }

    private async Task RefreshChangedPathsAsync(IReadOnlyList<string> paths)
    {
        if (_disposed || _root is null) return;

        // Ignore churn *inside* materialized ignored roots (.venv, node_modules, etc.).
        // For collapsed ignored trees that have never been materialized, ask Git about
        // only the changed paths before doing the substantially more expensive status refresh.
        // Events for the ignored root itself still flow so create/delete/rename stays visible.
        var relevantPaths = paths.Where(path => !IsInsideKnownIgnoredDirectory(path)).ToArray();
        if (relevantPaths.Length == 0) return;

        _watchRefreshCts?.Cancel();
        _watchRefreshCts?.Dispose();
        _watchRefreshCts = new CancellationTokenSource();
        var ct = _watchRefreshCts.Token;

        try
        {
            if (_isGitRepository)
            {
                relevantPaths = await RemoveIgnoredWatcherPathsAsync(relevantPaths, ct);
                if (relevantPaths.Length == 0) return;
            }

            var git = _isGitRepository ? await TryGetGitStatusAsync(_root, ct) : null;
            _gitIndex = FileTreeService.CreateGitIndex(git);

            var ignoredRulesChanged = relevantPaths.Any(path => string.Equals(Path.GetFileName(path), ".gitignore", StringComparison.OrdinalIgnoreCase));
            if (ignoredRulesChanged) await RefreshIgnoredMaterializedAsync(ct);

            UpdateMaterializedGitStates();

            var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var refreshAllMaterialized = relevantPaths.Any(IsProjectRootPath);
            if (refreshAllMaterialized)
            {
                // HEAD/index/ref changes can remove virtual deleted/rename-source rows
                // without touching the working-tree path again. Reconcile only directories
                // the user has already materialized; never recurse into collapsed branches.
                foreach (var loaded in _loadedDirectories) parents.Add(loaded);
            }
            else
            {
                foreach (var path in relevantPaths)
                {
                    if (!TryGetRelativeParent(path, out var parent)) continue;
                    if (parent.Length == 0 || _loadedDirectories.Contains(parent)) parents.Add(parent);
                }
            }

            foreach (var parent in parents.OrderBy(path => path.Count(ch => ch == '/')))
                await ReconcileDirectoryAsync(parent, ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _showError("Could not refresh files", ex.Message); }
    }


    private async Task<string[]> RemoveIgnoredWatcherPathsAsync(string[] paths, CancellationToken ct)
    {
        if (_root is null || paths.Length == 0) return paths;

        var candidates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            string full;
            try { full = Path.GetFullPath(path); }
            catch { continue; }

            if (string.Equals(full, _root, StringComparison.OrdinalIgnoreCase)) continue;
            var prefix = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

            var relative = FileTreeService.NormalizeRelativePath(Path.GetRelativePath(_root, full));
            // A materialized ignored root is itself visible. Let its own rename/delete
            // event through; only suppress churn beneath ignored roots.
            if (relative.Length > 0 && !_ignoredPaths.Contains(relative)) candidates[relative] = full;
        }

        if (candidates.Count == 0) return paths;

        IReadOnlySet<string> ignored;
        try
        {
            ignored = await _services.Git.GetIgnoredPathsAsync(_root, candidates.Keys, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch { return paths; }

        if (ignored.Count == 0) return paths;
        var ignoredFullPaths = ignored
            .Select(FileTreeService.NormalizeRelativePath)
            .Where(candidates.ContainsKey)
            .Select(relative => candidates[relative])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return paths.Where(path =>
        {
            try { return !ignoredFullPaths.Contains(Path.GetFullPath(path)); }
            catch { return true; }
        }).ToArray();
    }

    private async Task RefreshIgnoredMaterializedAsync(CancellationToken ct)
    {
        if (!_isGitRepository || _root is null) return;
        _ignoredPaths.Clear();
        var paths = _nodesByRelative.Values
            .Select(ModelOf)
            .Where(model => model is { Exists: true })
            .Select(model => model!.RelativePath)
            .ToArray();
        if (paths.Length == 0) return;

        try
        {
            var ignored = await _services.Git.GetIgnoredPathsAsync(_root, paths, ct);
            foreach (var path in ignored) _ignoredPaths.Add(FileTreeService.NormalizeRelativePath(path));
        }
        catch (OperationCanceledException) { throw; }
        catch { }
    }

    private void UpdateMaterializedGitStates()
    {
        foreach (var node in _nodesByRelative.Values.ToArray())
        {
            var model = ModelOf(node);
            if (model is null) continue;
            var state = IsIgnoredPath(model.RelativePath) ? FileGitState.Ignored : _gitIndex.GetState(model.RelativePath);
            if (state == model.GitState) continue;
            UpdateNode(node, model with { GitState = state });
        }
    }

    private bool IsInsideKnownIgnoredDirectory(string changedPath)
    {
        if (_root is null || _ignoredPaths.Count == 0) return false;

        string relative;
        try
        {
            var full = Path.GetFullPath(changedPath);
            var rootWithSeparator = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)) return false;
            relative = FileTreeService.NormalizeRelativePath(Path.GetRelativePath(_root, full));
        }
        catch
        {
            return false;
        }

        foreach (var ignored in _ignoredPaths)
        {
            if (relative.StartsWith(ignored + "/", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private bool IsProjectRootPath(string path)
    {
        if (_root is null) return false;
        try { return string.Equals(Path.GetFullPath(path), _root, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private bool TryGetRelativeParent(string changedPath, out string relativeParent)
    {
        relativeParent = string.Empty;
        if (_root is null) return false;

        string full;
        try { full = Path.GetFullPath(changedPath); }
        catch { return false; }

        var rootWithSeparator = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!string.Equals(full, _root, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)) return false;

        var parent = string.Equals(full, _root, StringComparison.OrdinalIgnoreCase) ? _root : Path.GetDirectoryName(full) ?? _root;
        relativeParent = FileTreeService.NormalizeRelativePath(Path.GetRelativePath(_root, parent));
        return true;
    }

    private void EnsureWatcher(string root)
    {
        if (_watcher is not null) return;
        _watcher = new FileWatchService(root, TimeSpan.FromMilliseconds(240));
        _watcher.Changed += Watcher_Changed;
    }

    private async Task<GitStatusSnapshot?> TryGetGitStatusAsync(string root, CancellationToken ct)
    {
        try { return await _services.Git.GetStatusAsync(root, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }

    private async Task CreateAsync(bool folder)
    {
        if (_root is null) return;

        var box = new TextBox
        {
            PlaceholderText = folder ? "Folder name" : "File name",
            MinWidth = 300
        };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = folder ? "New Folder" : "New File",
            Content = box,
            PrimaryButtonText = "Create",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var name = box.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        if (name is "." or ".." ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains(Path.DirectorySeparatorChar) ||
            name.Contains(Path.AltDirectorySeparatorChar))
        {
            _showError("Could not create item", "Enter a single valid Windows file or folder name.");
            return;
        }

        try
        {
            var path = Path.Combine(_root, name);
            EnsureInsideProject(path);
            if (folder)
            {
                Directory.CreateDirectory(path);
            }
            else
            {
                await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                await stream.FlushAsync();
                _open(path);
            }
            await RefreshChangedPathsAsync([path]);
        }
        catch (Exception ex)
        {
            _showError("Could not create item", ex.Message);
        }
    }

    private async Task RenameAsync(FileTreeNode item)
    {
        if (!item.Exists) return;
        var box = new TextBox { Text = item.Name, MinWidth = 300, SelectionStart = 0, SelectionLength = item.Name.Length };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Rename",
            Content = box,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        var proposedName = box.Text.Trim();
        if (string.IsNullOrWhiteSpace(proposedName) || proposedName == item.Name) return;
        if (proposedName is "." or ".." ||
            proposedName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            proposedName.Contains(Path.DirectorySeparatorChar) ||
            proposedName.Contains(Path.AltDirectorySeparatorChar))
        {
            _showError("Could not rename item", "Enter a single valid Windows file or folder name.");
            return;
        }

        try
        {
            var target = Path.Combine(Path.GetDirectoryName(item.FullPath)!, proposedName);
            EnsureInsideProject(target);
            if (item.IsDirectory) Directory.Move(item.FullPath, target); else File.Move(item.FullPath, target);
            _renamed?.Invoke(item.FullPath, target);
            await RefreshChangedPathsAsync([item.FullPath, target]);
        }
        catch (Exception ex) { _showError("Could not rename item", ex.Message); }
    }

    private async Task RecycleAsync(FileTreeNode item)
    {
        if (!item.Exists) return;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = $"Move '{item.Name}' to Recycle Bin?",
            Content = "This removes the item from the project but keeps it recoverable from the Windows Recycle Bin.",
            PrimaryButtonText = "Move to Recycle Bin",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            if (item.IsDirectory) FileSystem.DeleteDirectory(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            else FileSystem.DeleteFile(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            await RefreshChangedPathsAsync([item.FullPath]);
        }
        catch (Exception ex) { _showError("Could not move item to Recycle Bin", ex.Message); }
    }

    private void EnsureInsideProject(string path)
    {
        var root = Path.GetFullPath(_root ?? throw new InvalidOperationException("Project directory is unavailable."));
        var full = Path.GetFullPath(path);
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Path escapes the project directory.");
    }

    private static int IndexOfNode(IList<TreeViewNode> collection, TreeViewNode target)
    {
        for (var index = 0; index < collection.Count; index++)
        {
            if (ReferenceEquals(collection[index], target))
                return index;
        }

        return -1;
    }

    private void ClearTree()
    {
        _tree.RootNodes.Clear();
        _nodesByRelative.Clear();
        _loadedDirectories.Clear();
        _loadingDirectories.Clear();
    }

    private void RemoveNodeIndex(TreeViewNode node)
    {
        foreach (var child in node.Children.ToArray()) RemoveNodeIndex(child);
        if (ModelOf(node) is { } model)
        {
            _nodesByRelative.Remove(model.RelativePath);
            _loadedDirectories.Remove(model.RelativePath);
            _loadingDirectories.Remove(model.RelativePath);
        }
    }

    private static FileTreeNode? ModelOf(TreeViewNode node) =>
        node.Content is FrameworkElement { Tag: FileTreeNode model } ? model : null;

    private static TreeViewItem? FindTreeViewItem(DependencyObject? current)
    {
        while (current is not null && current is not TreeViewItem) current = VisualTreeHelper.GetParent(current);
        return current as TreeViewItem;
    }

    private static bool IsGitRoot(string root) => Directory.Exists(Path.Combine(root, ".git")) || File.Exists(Path.Combine(root, ".git"));

    private Button Small(Symbol symbol, string tip)
        => WinKeroUi.IconButton(symbol, tip, _services.Settings, 28, 28, new Thickness(6, 3, 6, 3));

    private static string FileGlyph(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".cs" or ".xaml" or ".cpp" or ".h" => "\uE943",
        ".json" or ".yaml" or ".yml" or ".toml" or ".md" => "\uE8A5",
        ".png" or ".jpg" or ".jpeg" or ".webp" => "\uEB9F",
        _ => "\uE8A5"
    };

    private static string GitBadge(FileGitState state) => state switch
    {
        FileGitState.Modified => "M",
        FileGitState.Added => "A",
        FileGitState.Deleted => "D",
        FileGitState.Renamed => "R",
        FileGitState.Untracked => "?",
        FileGitState.Ignored => "[I]",
        FileGitState.Conflict => "!",
        FileGitState.Mixed => "±",
        _ => string.Empty
    };

    private static string GitStateLabel(FileGitState state) => state switch
    {
        FileGitState.Untracked => "Untracked / new",
        FileGitState.Mixed => "Contains Git changes",
        _ => state.ToString()
    };

    private Brush? GitBrush(FileGitState state) => state switch
    {
        FileGitState.Added or FileGitState.Untracked => _addedBrush,
        FileGitState.Modified or FileGitState.Renamed or FileGitState.Mixed => _modifiedBrush,
        FileGitState.Deleted => _deletedBrush,
        FileGitState.Conflict => _conflictBrush,
        _ => null
    };

    private void OpenDefault(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { _showError("Could not open file", ex.Message); }
    }

    private void Reveal(string path)
    {
        try
        {
            var target = File.Exists(path) || Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path;
            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            psi.ArgumentList.Add("/select,");
            psi.ArgumentList.Add(target);
            Process.Start(psi);
        }
        catch (Exception ex) { _showError("Could not reveal in File Explorer", ex.Message); }
    }

    private static string ToGitBashPath(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.Length >= 3 && full[1] == ':')
            return $"/{char.ToLowerInvariant(full[0])}/{full[3..].Replace('\\', '/')}";
        return full.Replace('\\', '/');
    }

    private static string ToWslPath(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.Length >= 3 && full[1] == ':')
            return $"/mnt/{char.ToLowerInvariant(full[0])}/{full[3..].Replace('\\', '/')}";
        return full.Replace('\\', '/');
    }

    private static void Copy(string value)
    {
        var data = new DataPackage();
        data.SetText(value);
        Clipboard.SetContent(data);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _tree.Expanding -= Tree_Expanding;
        _tree.ItemInvoked -= Tree_ItemInvoked;
        _tree.RightTapped -= Tree_RightTapped;

        _refreshCts?.Cancel();
        _refreshCts?.Dispose();
        _watchRefreshCts?.Cancel();
        _watchRefreshCts?.Dispose();

        if (_watcher is not null)
        {
            _watcher.Changed -= Watcher_Changed;
            _ = _watcher.DisposeAsync();
            _watcher = null;
        }

        ClearTree();
        _ignoredPaths.Clear();
        Content = null;
        GC.SuppressFinalize(this);
    }
}
