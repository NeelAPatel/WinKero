using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WinKero.App.Services;
using WinKero.Core.Models;
using WinKero.Core.Panes;
using WinKero.Core.Search;

namespace WinKero.App.Dialogs;

public enum CommandPaletteResultKind
{
    OpenFile,
    NewSession,
    SwitchSession,
    NewProject,
    Settings,
    Panel,
    SplitPane,
    EqualizePanes,
    ToggleZoom
}

public sealed record CommandPaletteResult(
    CommandPaletteResultKind Kind,
    string? Path = null,
    ShellProfile? Profile = null,
    Guid? SessionId = null,
    RightPanelKind? Panel = null,
    PaneSplitDirection? SplitDirection = null,
    bool Elevated = false);

public sealed class CommandPaletteDialog
{
    private readonly AppServices _services;
    private readonly ProjectState? _project;
    private readonly ContentDialog _dialog;
    private readonly AutoSuggestBox _search;
    private readonly ListView _results;
    private readonly TextBlock _status;
    private readonly List<PaletteEntry> _entries = [];
    private CommandPaletteResult? _selected;

    public CommandPaletteDialog(AppServices services, ProjectState? project, XamlRoot xamlRoot)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _project = project;

        _search = new AutoSuggestBox
        {
            PlaceholderText = "Search commands, sessions, shells, and project files…",
            QueryIcon = new SymbolIcon(Symbol.Find),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _search.TextChanged += Search_TextChanged;
        _search.KeyDown += Search_KeyDown;

        _results = new ListView
        {
            IsItemClickEnabled = true,
            SelectionMode = ListViewSelectionMode.Single,
            MaxHeight = 460
        };
        _results.ItemClick += Results_ItemClick;
        _results.KeyDown += Results_KeyDown;
        _results.SelectionChanged += (_, _) => UpdateSelectionVisual();

        _status = new TextBlock
        {
            Opacity = 0.62,
            FontSize = 11,
            Margin = new Thickness(4, 0, 4, 0),
            Text = "Loading…"
        };

        var panel = new Grid { Width = 680, MinHeight = 360 };
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_results, 1);
        Grid.SetRow(_status, 2);
        panel.Children.Add(_search);
        panel.Children.Add(_results);
        panel.Children.Add(_status);

        _dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Title = "Command Palette",
            Content = panel,
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.None
        };
        _dialog.Opened += (_, _) => _search.Focus(FocusState.Programmatic);
    }

    public async Task<CommandPaletteResult?> ShowAsync(CancellationToken cancellationToken = default)
    {
        await BuildEntriesAsync(cancellationToken);
        ApplyFilter(string.Empty);
        await _dialog.ShowAsync();
        return _selected;
    }

    private async Task BuildEntriesAsync(CancellationToken cancellationToken)
    {
        _entries.Clear();
        AddStaticCommands();
        AddSessions();
        AddShellCommands();
        await AddProjectFilesAsync(cancellationToken);
        _status.Text = $"{_entries.Count:N0} commands and items · ↑↓ navigate · Enter run · Esc close";
    }

    private void AddStaticCommands()
    {
        Add("New Project…", "Workspace", "open folder project", new(CommandPaletteResultKind.NewProject));
        Add("Settings", "Application", "preferences appearance terminal font", new(CommandPaletteResultKind.Settings));
        Add("Show Files", "Panel", "right sidebar files explorer", new(CommandPaletteResultKind.Panel, Panel: RightPanelKind.Files));
        Add("Show Git", "Panel", "right sidebar source control", new(CommandPaletteResultKind.Panel, Panel: RightPanelKind.Git));
        Add("Show Info", "Panel", "right sidebar processes ports directory", new(CommandPaletteResultKind.Panel, Panel: RightPanelKind.Info));
        Add("Equalize Panes", "Pane", "resize split layout", new(CommandPaletteResultKind.EqualizePanes));
        Add("Toggle Pane Zoom", "Pane", "maximize restore focused pane", new(CommandPaletteResultKind.ToggleZoom));
    }

    private void AddSessions()
    {
        if (_project is null) return;
        foreach (var session in _project.Sessions)
            Add(session.DisplayTitle, "Open Session", $"tab {session.Id:N}", new(CommandPaletteResultKind.SwitchSession, SessionId: session.Id));
    }

    private void AddShellCommands()
    {
        foreach (var profile in _services.ShellProfiles.VisibleProfiles)
        {
            Add($"New Session: {profile.DisplayName}", "Shell", $"terminal profile {profile.Source}", new(CommandPaletteResultKind.NewSession, Profile: profile));
            if (profile.SupportsElevation)
                Add($"New Session: {profile.DisplayName} — Administrator", "Shell", "admin elevated UAC", new(CommandPaletteResultKind.NewSession, Profile: profile, Elevated: true));

            foreach (var direction in Enum.GetValues<PaneSplitDirection>())
            {
                Add($"Split {direction}: {profile.DisplayName}", "Pane", $"terminal split {direction} shell", new(CommandPaletteResultKind.SplitPane, Profile: profile, SplitDirection: direction));
                if (profile.SupportsElevation)
                    Add($"Split {direction}: {profile.DisplayName} — Administrator", "Pane", $"admin elevated UAC split {direction}", new(CommandPaletteResultKind.SplitPane, Profile: profile, SplitDirection: direction, Elevated: true));
            }
        }
    }

    private async Task AddProjectFilesAsync(CancellationToken cancellationToken)
    {
        var root = _project?.ResolvedDirectory ?? _project?.PinnedDirectory;
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return;

        IReadOnlyList<string> relativeFiles;
        if (IsGitRoot(root) && _services.IsGitAvailable())
        {
            try { relativeFiles = await _services.Git.GetProjectFilesAsync(root, cancellationToken); }
            catch { relativeFiles = EnumerateProjectFiles(root, cancellationToken); }
        }
        else relativeFiles = EnumerateProjectFiles(root, cancellationToken);

        foreach (var relative in relativeFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!IsWithinRoot(root, full)) continue;
            Add(relative, "File", $"open file {Path.GetFileName(relative)}", new(CommandPaletteResultKind.OpenFile, Path: full));
        }
    }

    private void Search_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) ApplyFilter(sender.Text);
    }

    private void Search_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Down)
        {
            if (_results.Items.Count > 0)
            {
                var index = _results.SelectedIndex < 0 ? 0 : Math.Min(_results.SelectedIndex + 1, _results.Items.Count - 1);
                _results.SelectedIndex = index;
                _results.ScrollIntoView(_results.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Up)
        {
            if (_results.Items.Count > 0)
            {
                var index = _results.SelectedIndex <= 0 ? 0 : _results.SelectedIndex - 1;
                _results.SelectedIndex = index;
                _results.ScrollIntoView(_results.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Enter)
        {
            ActivateSelected();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            _dialog.Hide();
            e.Handled = true;
        }
    }

    private void Results_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) { ActivateSelected(); e.Handled = true; }
        else if (e.Key == VirtualKey.Escape) { _dialog.Hide(); e.Handled = true; }
    }

    private void Results_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PaletteRow row) Complete(row.Entry.Result);
    }

    private void ActivateSelected()
    {
        if (_results.SelectedItem is PaletteRow row) Complete(row.Entry.Result);
        else if (_results.Items.FirstOrDefault() is PaletteRow first) Complete(first.Entry.Result);
    }

    private void Complete(CommandPaletteResult result)
    {
        _selected = result;
        _dialog.Hide();
    }

    private void ApplyFilter(string? query)
    {
        _results.Items.Clear();
        IEnumerable<PaletteEntry> matches;
        var q = query?.Trim() ?? string.Empty;
        if (q.Length == 0)
            matches = _entries.OrderBy(e => e.Category).ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).Take(140);
        else
            matches = _entries
                .Select(e => (Entry: e, Score: Math.Max(FuzzyPathSearch.Score(q, e.SearchText), FuzzyPathSearch.Score(q, e.Title))))
                .Where(x => x.Score > int.MinValue / 2)
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Entry.Title.Length)
                .Take(140)
                .Select(x => x.Entry);

        foreach (var entry in matches) _results.Items.Add(new PaletteRow(entry));
        _results.SelectedIndex = _results.Items.Count > 0 ? 0 : -1;
        _status.Text = _results.Items.Count == 0 ? "No matches" : $"{_results.Items.Count:N0} matches · ↑↓ navigate · Enter run · Esc close";
    }

    private void UpdateSelectionVisual()
    {
        // ListView owns the native selection visuals. Keeping this method makes selection changes explicit
        // and gives us one place to add future preview behavior without changing the command model.
    }

    private void Add(string title, string category, string keywords, CommandPaletteResult result)
        => _entries.Add(new PaletteEntry(title, category, $"{title} {category} {keywords}", result));

    private static IReadOnlyList<string> EnumerateProjectFiles(string root, CancellationToken cancellationToken)
    {
        const int maxFiles = 50_000;
        var files = new List<string>(Math.Min(4096, maxFiles));
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0 && files.Count < maxFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            IEnumerable<string> entries;
            try { entries = Directory.EnumerateFileSystemEntries(directory); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException) { continue; }
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                FileAttributes attributes;
                try { attributes = File.GetAttributes(entry); } catch { continue; }
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (string.Equals(Path.GetFileName(entry), ".git", StringComparison.OrdinalIgnoreCase)) continue;
                    pending.Push(entry);
                }
                else
                {
                    files.Add(Path.GetRelativePath(root, entry));
                    if (files.Count >= maxFiles) break;
                }
            }
        }
        return files;
    }

    private static bool IsGitRoot(string root)
    {
        var dotGit = Path.Combine(root, ".git");
        return Directory.Exists(dotGit) || File.Exists(dotGit);
    }

    private static bool IsWithinRoot(string root, string path)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalizedPath = Path.GetFullPath(path);
        return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record PaletteEntry(string Title, string Category, string SearchText, CommandPaletteResult Result);

    private sealed class PaletteRow
    {
        public PaletteRow(PaletteEntry entry) => Entry = entry;
        public PaletteEntry Entry { get; }
        public override string ToString() => $"{Entry.Title}    · {Entry.Category}";
    }
}
