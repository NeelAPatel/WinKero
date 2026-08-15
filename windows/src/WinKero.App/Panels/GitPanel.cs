using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.VisualBasic.FileIO;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using WinKero.App.DesignSystem;
using WinKero.App.Services;
using WinKero.Core.Git;
using WinKero.Core.Models;

namespace WinKero.App.Panels;

public sealed class GitPanel : UserControl, IRefreshablePanel, IDisposable
{
    private readonly AppServices _services;
    private readonly ProjectState? _project;
    private readonly Action<string, bool> _openDiff;
    private readonly Action<string> _openCommitDiff;
    private readonly Action<string> _openFile;
    private readonly Action<string, string> _showError;
    private readonly StackPanel _changes = new() { Spacing = WinKeroUi.SpaceS };
    private readonly StackPanel _history = new() { Spacing = WinKeroUi.SpaceXs };
    private readonly TextBox _commitMessage = new() { PlaceholderText = "Commit message", AcceptsReturn = true, MinHeight = WinKeroUi.GitCommitMessageMinHeight, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _branch = new();
    private readonly TextBlock _path = new() { Opacity = 0.55, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly AutoSuggestBox _filter = new() { PlaceholderText = "Filter changes" };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, Visibility = Visibility.Collapsed };
    private readonly SplitButton _commitButton = new() { Content = "Commit Staged", HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = false };
    private readonly Dictionary<CommitMode, MenuFlyoutItem> _commitMenuItems = [];
    private GitStatusSnapshot? _status;
    private CommitMode? _primaryCommitMode;
    private bool _hasCommitHistory;
    private CancellationTokenSource? _refreshCts;
    private bool _disposed;

    public GitPanel(AppServices services, ProjectState? project, Action<string, bool> openDiff, Action<string> openCommitDiff, Action<string> openFile, Action<string, string> showError)
    {
        _services = services; _project = project; _openDiff = openDiff; _openCommitDiff = openCommitDiff; _openFile = openFile; _showError = showError; BuildUi();
    }

    private string? Repo => _project?.ResolvedDirectory ?? _project?.PinnedDirectory;

    private void BuildUi()
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        WinKeroUi.ApplyTextRole(_branch, _services.Settings, WinKeroTextRole.BodyStrong, legacyFontSize: 11, legacySemiBold: true);
        WinKeroUi.ApplyTextRole(_path, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 10);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var top = new StackPanel
        {
            Spacing = legacy ? 6 : WinKeroUi.SpaceS,
            Padding = legacy ? new Thickness(8, 5, 8, 6) : new Thickness(WinKeroUi.SpaceM, WinKeroUi.SpaceS, WinKeroUi.SpaceM, WinKeroUi.SpaceS)
        };
        var header = new Grid { ColumnSpacing = legacy ? 0 : WinKeroUi.SpaceXs };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var labels = new StackPanel { Spacing = legacy ? 1 : 0 };
        labels.Children.Add(_branch);
        labels.Children.Add(_path);
        header.Children.Add(labels);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = legacy ? 0 : WinKeroUi.SpaceXs };
        var refresh = Small(Symbol.Refresh, "Refresh");
        refresh.Click += async (_, _) => await RefreshAsync();
        buttons.Children.Add(refresh);
        var overflow = new DropDownButton { Content = new SymbolIcon(Symbol.More), Flyout = BuildOverflowMenu() };
        WinKeroUi.ConfigureDropDownButton(overflow, _services.Settings, 28, 28, new Thickness(6, 3, 6, 3));
        ToolTipService.SetToolTip(overflow, "Git actions");
        buttons.Children.Add(overflow);
        Grid.SetColumn(buttons, 1);
        header.Children.Add(buttons);
        top.Children.Add(header);
        top.Children.Add(_filter);
        _filter.TextChanged += (_, e) => { if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput) RenderChanges(); };
        top.Children.Add(_progress);
        root.Children.Add(top);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var body = new StackPanel
        {
            Spacing = legacy ? 12 : WinKeroUi.SpaceL,
            Padding = legacy ? new Thickness(8, 3, 8, 12) : new Thickness(WinKeroUi.SpaceM, WinKeroUi.SpaceXs, WinKeroUi.SpaceM, WinKeroUi.SpaceL)
        };
        var changesHeader = new TextBlock { Text = "Changes" };
        WinKeroUi.ApplyTextRole(changesHeader, _services.Settings, WinKeroTextRole.BodyStrong, legacyFontSize: 12, legacySemiBold: true);
        body.Children.Add(changesHeader);
        body.Children.Add(_changes);
        body.Children.Add(_commitMessage);
        _commitMessage.TextChanged += (_, _) => UpdateCommitUi();

        var commitAccelerator = new KeyboardAccelerator { Key = VirtualKey.Enter, Modifiers = VirtualKeyModifiers.Control };
        commitAccelerator.Invoked += async (_, args) => { args.Handled = true; await CommitPrimaryAsync(); };
        _commitMessage.KeyboardAccelerators.Add(commitAccelerator);
        _commitButton.Click += async (_, _) => await CommitPrimaryAsync();
        _commitButton.Flyout = BuildCommitMenu();
        body.Children.Add(_commitButton);

        var recentHeader = new TextBlock { Text = "Recent Commits", Margin = new Thickness(0, legacy ? 6 : WinKeroUi.SpaceS, 0, 0) };
        WinKeroUi.ApplyTextRole(recentHeader, _services.Settings, WinKeroTextRole.BodyStrong, legacyFontSize: 12, legacySemiBold: true);
        body.Children.Add(recentHeader);
        body.Children.Add(_history);
        scroll.Content = body;
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Content = root;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed) return; var repo = Repo; _path.Text = repo ?? "No project directory";
        if (string.IsNullOrWhiteSpace(repo) || !Directory.Exists(repo)) { _status = null; _branch.Text = "No project"; _changes.Children.Clear(); _history.Children.Clear(); UpdateCommitUi(); return; }
        if (!IsGit(repo)) { _status = null; _branch.Text = "No Git Repository"; RenderInitialize(repo); UpdateCommitUi(); return; }
        _refreshCts?.Cancel(); _refreshCts?.Dispose(); _refreshCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); var ct = _refreshCts.Token; _progress.Visibility = Visibility.Visible;
        try
        {
            var statusTask = _services.Git.GetStatusAsync(repo, ct); var commitsTask = _services.Git.GetRecentCommitsAsync(repo, 30, ct); _status = await statusTask; var commits = await commitsTask; _hasCommitHistory = commits.Count > 0; _branch.Text = (_status.Branch.Head ?? "Detached HEAD") + (_status.Branch.IsPublished ? string.Empty : " · unpublished"); RenderChanges(); RenderHistory(commits); UpdateCommitUi();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _showError("Could not refresh Git", ex.Message); }
        finally { _progress.Visibility = Visibility.Collapsed; }
    }

    private void RenderChanges()
    {
        _changes.Children.Clear(); if (_status is null) return; var query = _filter.Text;
        var files = _status.Files.Where(f => !f.IsIgnored && (string.IsNullOrWhiteSpace(query) || f.Path.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        AddGroup("Conflicts", files.Where(f => f.IsConflict), GitAction.Resolve);
        AddGroup("Staged", files.Where(f => !f.IsConflict && f.HasIndexChanges), GitAction.Unstage);
        AddGroup("Changes", files.Where(f => !f.IsConflict && f.HasWorkTreeChanges), GitAction.Stage);
        if (files.Length == 0)
        {
            var clean = new TextBlock { Text = "Working tree clean", Opacity = 0.65, Margin = new Thickness(WinKeroUi.SpaceXs, WinKeroUi.SpaceXs, 0, WinKeroUi.SpaceXs) };
            WinKeroUi.ApplyTextRole(clean, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 11);
            _changes.Children.Add(clean);
        }
    }

    private void AddGroup(string name, IEnumerable<GitFileStatus> files, GitAction primary)
    {
        var list = files.ToArray();
        if (list.Length == 0) return;

        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        var header = new TextBlock
        {
            Text = $"{name}  {list.Length}",
            Opacity = 0.65,
            Margin = legacy ? new Thickness(2, 2, 0, 0) : new Thickness(WinKeroUi.SpaceXs, 0, 0, 0)
        };
        WinKeroUi.ApplyTextRole(header, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 10);
        _changes.Children.Add(header);
        foreach (var file in list) _changes.Children.Add(BuildFileRow(file, primary));
    }

    private FrameworkElement BuildFileRow(GitFileStatus file, GitAction primary)
    {
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        var grid = new Grid
        {
            Padding = legacy ? new Thickness(2, 3, 0, 3) : new Thickness(0, WinKeroUi.SpaceXs, 0, WinKeroUi.SpaceXs),
            ColumnSpacing = legacy ? 0 : WinKeroUi.SpaceXs
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock { Text = Path.GetFileName(file.Path), TextTrimming = TextTrimming.CharacterEllipsis };
        WinKeroUi.ApplyTextRole(title, _services.Settings, WinKeroTextRole.Body, legacyFontSize: 11);
        var path = new TextBlock { Text = file.Path, Opacity = 0.5, TextTrimming = TextTrimming.CharacterEllipsis };
        WinKeroUi.ApplyTextRole(path, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 9);
        var openContent = new StackPanel { Spacing = 0 };
        openContent.Children.Add(title);
        openContent.Children.Add(path);
        var open = new Button
        {
            Content = openContent,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        WinKeroUi.ConfigureRowButton(open, _services.Settings, new Thickness(4, 2, 4, 2));
        open.Click += (_, _) => _openDiff(file.Path, file.HasIndexChanges && !file.HasWorkTreeChanges);
        grid.Children.Add(open);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = legacy ? 0 : WinKeroUi.SpaceXs };
        var main = Small(primary == GitAction.Unstage ? Symbol.Remove : Symbol.Add, primary.ToString());
        main.Click += async (_, _) => await ApplyActionAsync(file, primary);
        actions.Children.Add(main);
        var discard = Small(Symbol.Undo, "Discard");
        discard.IsEnabled = file.HasWorkTreeChanges;
        discard.Click += async (_, _) => await DiscardAsync(file);
        actions.Children.Add(discard);
        var fileButton = Small(Symbol.Document, "Open file");
        fileButton.Click += (_, _) => _openFile(Path.Combine(Repo!, file.Path));
        actions.Children.Add(fileButton);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);
        return grid;
    }

    private async Task ApplyActionAsync(GitFileStatus file, GitAction action)
    {
        if (Repo is not { } repo) return; try { if (action == GitAction.Unstage) await _services.Git.UnstageAsync(repo, [file.Path]); else await _services.Git.StageAsync(repo, [file.Path]); await RefreshAsync(); } catch (Exception ex) { _showError("Git action failed", ex.Message); }
    }

    private async Task DiscardAsync(GitFileStatus file)
    {
        if (Repo is not { } repo) return; var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = $"Discard changes to {Path.GetFileName(file.Path)}?", Content = file.IsUntracked ? "The untracked file will be moved to the Recycle Bin." : "This replaces the working copy with Git's tracked version.", PrimaryButtonText = "Discard", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return; try { if (file.IsUntracked) FileSystem.DeleteFile(Path.Combine(repo, file.Path), UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); else await _services.Git.DiscardAsync(repo, [file.Path]); await RefreshAsync(); } catch (Exception ex) { _showError("Could not discard changes", ex.Message); }
    }

    private MenuFlyout BuildCommitMenu()
    {
        var menu = new MenuFlyout();
        void Add(string text, CommitMode mode)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => await CommitAsync(mode);
            _commitMenuItems[mode] = item;
            menu.Items.Add(item);
        }
        Add("Commit Staged", CommitMode.Staged); Add("Stage All & Commit", CommitMode.StageAll); menu.Items.Add(new MenuFlyoutSeparator()); Add("Amend Last Commit", CommitMode.Amend); Add("Stage All & Amend", CommitMode.StageAllAmend);
        return menu;
    }

    private void UpdateCommitUi()
    {
        var primary = GitCommitPolicy.SelectPrimaryAction(_status);
        _primaryCommitMode = primary switch
        {
            GitPrimaryCommitAction.CommitStaged => CommitMode.Staged,
            GitPrimaryCommitAction.StageAllAndCommit => CommitMode.StageAll,
            _ => null
        };

        _commitButton.Content = primary switch
        {
            GitPrimaryCommitAction.CommitStaged => "Commit Staged",
            GitPrimaryCommitAction.StageAllAndCommit => "Stage All & Commit",
            _ when _status?.ConflictCount > 0 => "Resolve Conflicts to Commit",
            _ => "Nothing to Commit"
        };

        var status = _status;
        var hasMessage = !string.IsNullOrWhiteSpace(_commitMessage.Text);
        _commitButton.IsEnabled = _primaryCommitMode is not null && hasMessage;
        _commitMessage.PlaceholderText = status switch
        {
            null => "Commit message",
            { ConflictCount: > 0 } => $"Resolve {status.ConflictCount} conflict(s) before committing",
            { StagedCount: > 0 } => $"Commit message · {status.StagedCount} staged",
            { UnstagedCount: > 0 } => $"Commit message · {status.UnstagedCount} change(s) will be staged",
            _ => "Working tree clean"
        };

        if (_commitMenuItems.Count == 0) return;
        var noConflicts = status is { ConflictCount: 0 };
        var hasAnyChanges = status is not null && (status.StagedCount > 0 || status.UnstagedCount > 0);
        _commitMenuItems[CommitMode.Staged].IsEnabled = noConflicts && status!.StagedCount > 0 && hasMessage;
        _commitMenuItems[CommitMode.StageAll].IsEnabled = noConflicts && hasAnyChanges && hasMessage;
        _commitMenuItems[CommitMode.Amend].IsEnabled = noConflicts && _hasCommitHistory;
        _commitMenuItems[CommitMode.StageAllAmend].IsEnabled = noConflicts && _hasCommitHistory && hasAnyChanges;
    }

    private async Task CommitPrimaryAsync()
    {
        if (_primaryCommitMode is not { } mode || !_commitButton.IsEnabled) return;
        await CommitAsync(mode);
    }

    private async Task CommitAsync(CommitMode mode)
    {
        if (Repo is not { } repo) return; var message = _commitMessage.Text.Trim(); try
        {
            switch (mode)
            {
                case CommitMode.Staged: await _services.Git.CommitAsync(repo, message); break;
                case CommitMode.StageAll: await _services.Git.StageAllAndCommitAsync(repo, message); break;
                case CommitMode.Amend when string.IsNullOrWhiteSpace(message): await _services.Git.AmendNoEditAsync(repo); break;
                case CommitMode.Amend: await _services.Git.CommitAsync(repo, message, amend: true); break;
                case CommitMode.StageAllAmend: await _services.Git.StageAllAndCommitAsync(repo, message, amend: true); break;
            }
            _commitMessage.Text = string.Empty; await RefreshAsync();
        }
        catch (Exception ex) { _showError("Commit failed", ex.Message); }
    }

    private MenuFlyout BuildOverflowMenu()
    {
        var menu = new MenuFlyout();
        AddAsync(menu, "Fetch", async repo => await _services.Git.FetchAsync(repo)); AddAsync(menu, "Pull (Fast-forward Only)", async repo => await _services.Git.PullFastForwardOnlyAsync(repo)); AddAsync(menu, "Push", async repo => await _services.Git.PushAsync(repo)); AddAsync(menu, "Publish Branch", PublishAsync); AddAsync(menu, "Sync Changes", async repo => await _services.Git.SyncAsync(repo)); menu.Items.Add(new MenuFlyoutSeparator()); AddAsync(menu, "Stash All Changes", async repo => await _services.Git.StashAllAsync(repo)); AddAsync(menu, "Pop Stash", async repo => await _services.Git.PopStashAsync(repo)); menu.Items.Add(new MenuFlyoutSeparator());
        var copyChanged = new MenuFlyoutItem { Text = "Copy Changed Paths" }; copyChanged.Click += (_, _) => { if (_status is null) return; Copy(string.Join(Environment.NewLine, _status.Files.Where(f => !f.IsIgnored).Select(f => f.Path))); }; menu.Items.Add(copyChanged); var copyRepo = new MenuFlyoutItem { Text = "Copy Repository Path" }; copyRepo.Click += (_, _) => { if (Repo is { } r) Copy(r); }; menu.Items.Add(copyRepo); var reveal = new MenuFlyoutItem { Text = "Reveal Repository in Explorer" }; reveal.Click += (_, _) => { if (Repo is { } r) Process.Start(new ProcessStartInfo("explorer.exe", r) { UseShellExecute = true }); }; menu.Items.Add(reveal); var discardAll = new MenuFlyoutItem { Text = "Discard All Changes" }; discardAll.Click += async (_, _) => await DiscardAllAsync(); menu.Items.Add(discardAll); return menu;
    }

    private void AddAsync(MenuFlyout menu, string text, Func<string, Task> action)
    {
        var item = new MenuFlyoutItem { Text = text }; item.Click += async (_, _) => { if (Repo is not { } repo) return; await RunOperationAsync(text, () => action(repo)); }; menu.Items.Add(item);
    }

    private async Task PublishAsync(string repo)
    {
        if (_status?.Branch.Head is not { } branch) throw new InvalidOperationException("Cannot publish a detached HEAD."); var remotes = await _services.Git.GetRemotesAsync(repo); var remote = remotes.FirstOrDefault(r => r == "origin") ?? remotes.FirstOrDefault() ?? throw new InvalidOperationException("Repository has no remotes."); await _services.Git.PublishAsync(repo, remote, branch);
    }

    private async Task RunOperationAsync(string name, Func<Task> action)
    {
        _progress.Visibility = Visibility.Visible; try { await action(); await RefreshAsync(); } catch (Exception ex) { _showError(name + " failed", ex.Message); } finally { _progress.Visibility = Visibility.Collapsed; }
    }

    private async Task DiscardAllAsync()
    {
        if (Repo is not { } repo || _status is null) return; var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Discard all Git changes?", Content = "Tracked changes will be restored. Untracked files will be moved to the Windows Recycle Bin. This does not touch ignored files.", PrimaryButtonText = "Discard All", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return; try { foreach (var file in _status.Files.Where(f => f.IsUntracked)) { var full = Path.Combine(repo, file.Path); if (File.Exists(full)) FileSystem.DeleteFile(full, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); else if (Directory.Exists(full)) FileSystem.DeleteDirectory(full, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); } await _services.Git.DiscardAllTrackedAsync(repo); await RefreshAsync(); } catch (Exception ex) { _showError("Could not discard all changes", ex.Message); }
    }

    private void RenderHistory(IReadOnlyList<GitCommitInfo> commits)
    {
        _history.Children.Clear();
        var legacy = WinKeroUi.IsLegacy(_services.Settings);
        foreach (var commit in commits)
        {
            var refs = commit.References.Count == 0 ? string.Empty : " · " + string.Join(" · ", commit.References.Take(3));
            var subject = new TextBlock { Text = commit.Subject, TextTrimming = TextTrimming.CharacterEllipsis };
            WinKeroUi.ApplyTextRole(subject, _services.Settings, WinKeroTextRole.Body, legacyFontSize: 11);
            var meta = new TextBlock
            {
                Text = $"{commit.ShortHash} · {commit.Author}{refs}",
                Opacity = 0.55,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            WinKeroUi.ApplyTextRole(meta, _services.Settings, WinKeroTextRole.Caption, legacyFontSize: 9);

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.Children.Add(subject);
            Grid.SetRow(meta, 1);
            grid.Children.Add(meta);

            var row = new Button { HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = grid };
            WinKeroUi.ConfigureRowButton(row, _services.Settings, new Thickness(5, 4, 5, 4));
            row.Click += (_, _) => _openCommitDiff(commit.Hash);
            row.ContextFlyout = CommitContext(commit);
            ToolTipService.SetToolTip(row, "Open commit diff");
            _history.Children.Add(row);
        }
    }

    private MenuFlyout CommitContext(GitCommitInfo commit)
    {
        var menu = new MenuFlyout(); var open = new MenuFlyoutItem { Text = "Open Commit Diff" }; open.Click += (_, _) => _openCommitDiff(commit.Hash); menu.Items.Add(open); menu.Items.Add(new MenuFlyoutSeparator()); var hash = new MenuFlyoutItem { Text = "Copy Commit Hash" }; hash.Click += (_, _) => Copy(commit.Hash); menu.Items.Add(hash); var message = new MenuFlyoutItem { Text = "Copy Commit Message" }; message.Click += (_, _) => Copy(commit.Subject); menu.Items.Add(message); return menu;
    }

    private void RenderInitialize(string repo)
    {
        _changes.Children.Clear(); _history.Children.Clear(); var button = new Button { Content = "Initialize Repository" }; button.Click += async (_, _) => { try { await _services.Git.InitAsync(repo); await RefreshAsync(); } catch (Exception ex) { _showError("Could not initialize repository", ex.Message); } }; _changes.Children.Add(button);
    }

    private static bool IsGit(string path) => Directory.Exists(Path.Combine(path, ".git")) || File.Exists(Path.Combine(path, ".git"));
    private Button Small(Symbol symbol, string tip)
        => WinKeroUi.IconButton(symbol, tip, _services.Settings, 28, 28, new Thickness(6, 3, 6, 3));
    private static void Copy(string value) { var data = new DataPackage(); data.SetText(value); Clipboard.SetContent(data); }
    public void Dispose() { if (_disposed) return; _disposed = true; _refreshCts?.Cancel(); _refreshCts?.Dispose(); GC.SuppressFinalize(this); }
    private enum GitAction { Stage, Unstage, Resolve }
    private enum CommitMode { Staged, StageAll, Amend, StageAllAmend }
}
