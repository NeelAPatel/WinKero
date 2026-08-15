using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;
using WinKero.App.DesignSystem;
using WinKero.App.Services;
using WinKero.Core.Models;
using WinKero.Core.Services;

namespace WinKero.App;

public sealed class SettingsWindow : Window
{
    private readonly App _app;
    private readonly AppServices _services;
    private AppSettings _working;
    private readonly NavigationView _navigation = new() { PaneDisplayMode = NavigationViewPaneDisplayMode.LeftCompact, IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed };
    private readonly Grid _root = new();
    private TextBlock _preview = new();
    private bool _loading;
    private string? _initialSection;

    public event EventHandler? SettingsChanged;

    public SettingsWindow(App app, AppServices services, string? section = null)
    {
        _app = app;
        _services = services;
        _working = services.Settings;
        _initialSection = section;
        Title = "WinKero Settings";
        AppWindow.Resize(new Windows.Graphics.SizeInt32(900, 720));
        BuildShell();
        _app.RegisterUiDensityRoot(_root);
        ApplyTheme();
        Activated += SettingsWindow_Activated;
    }

    private void BuildShell()
    {
        _root.Children.Add(_navigation);
        Content = _root;
        _navigation.Header = new TextBlock { Text = "Settings", Style = WinKeroUi.Style("TitleTextBlockStyle"), Margin = new Thickness(0, 0, 0, WinKeroUi.SpaceS) };
        AddNavigationItem("Appearance", "\uE790");
        AddNavigationItem("Interface", "\uE771");
        AddNavigationItem("Colors", "\uE2B1");
        AddNavigationItem("Font", "\uE8D2");
        AddNavigationItem("Sidebar", "\uE700");
        AddNavigationItem("Terminal", "\uE756");
        AddNavigationItem("Text Editing", "\uE70F");
        _navigation.FooterMenuItems.Add(new NavigationViewItem { Content = "Reset to Defaults", Tag = "Reset", Icon = new FontIcon { Glyph = "\uE777" } });
        _navigation.SelectionChanged += Navigation_SelectionChanged;
        _navigation.SelectedItem = _navigation.MenuItems[0];
    }

    private void AddNavigationItem(string title, string glyph)
        => _navigation.MenuItems.Add(new NavigationViewItem { Content = title, Tag = title, Icon = new FontIcon { Glyph = glyph } });

    private async void SettingsWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (_initialSection is null || _navigation.SelectedItem is not null && string.Equals((_navigation.SelectedItem as NavigationViewItem)?.Tag as string, _initialSection, StringComparison.OrdinalIgnoreCase)) return;
        var item = _navigation.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(x => string.Equals(x.Tag as string, _initialSection, StringComparison.OrdinalIgnoreCase));
        if (item is not null) _navigation.SelectedItem = item;
        _initialSection = null;
        await Task.CompletedTask;
    }

    private async void Navigation_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag) return;
        if (tag == "Reset") { await ResetAsync(); return; }
        _navigation.Content = tag switch
        {
            "Appearance" => BuildAppearancePage(),
            "Interface" => BuildInterfacePage(),
            "Colors" => BuildColorsPage(),
            "Font" => BuildFontPage(),
            "Sidebar" => BuildSidebarPage(),
            "Terminal" => BuildTerminalPage(),
            "Text Editing" => BuildTextEditingPage(),
            _ => new TextBlock { Text = tag }
        };
    }

    private FrameworkElement BuildAppearancePage()
    {
        var panel = PagePanel("Appearance", "Use Windows-native theme and toolbar behavior.");
        panel.Children.Add(SectionHeader("App theme"));
        var themes = new RadioButtons { ItemsSource = Enum.GetValues<AppearanceMode>(), SelectedItem = _working.Appearance };
        themes.SelectionChanged += async (_, _) => { if (themes.SelectedItem is AppearanceMode value) { _working = _working with { Appearance = value }; ApplyTheme(); await SaveAsync(); } };
        panel.Children.Add(themes);
        panel.Children.Add(SectionHeader("Toolbar visibility"));
        var toolbar = Combo(Enum.GetValues<ToolbarVisibilityMode>(), _working.ToolbarVisibility);
        toolbar.SelectionChanged += async (_, _) => { if (toolbar.SelectedItem is ToolbarVisibilityMode value) { _working = _working with { ToolbarVisibility = value }; await SaveAsync(); } };
        panel.Children.Add(toolbar);
        return Scroll(panel);
    }

    private FrameworkElement BuildInterfacePage()
    {
        var panel = PagePanel("Interface", "Choose how WinUI 3 sizes native controls. WinKero-owned layout is migrated separately through the design system.");
        panel.Children.Add(SectionHeader("Control sizing"));

        var options = new[]
        {
            new UiDensityOption(UiDensityMode.Legacy, "Original (v0.1.1)", "Preserves WinKero's stabilized v0.1.1 sizing while the standards migration is in progress."),
            new UiDensityOption(UiDensityMode.Default, "Windows 11 — Default", "Uses the default sizing provided by the Windows App SDK version WinKero currently targets."),
            new UiDensityOption(UiDensityMode.Compact, "Windows 11 — Compact", "Uses Microsoft's official Compact resources where WinUI 3 defines them; controls without Compact overrides remain on Microsoft defaults.")
        };

        var selected = options.First(option => option.Mode == _working.UiDensity);
        var density = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = options,
            DisplayMemberPath = nameof(UiDensityOption.Label),
            SelectedItem = selected
        };

        var description = new TextBlock
        {
            Text = selected.Description,
            Opacity = 0.62,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 680
        };

        var save = new Button
        {
            Content = "Save",
            HorizontalAlignment = HorizontalAlignment.Left,
            IsEnabled = false
        };

        density.SelectionChanged += (_, _) =>
        {
            if (density.SelectedItem is not UiDensityOption option) return;
            description.Text = option.Description;
            save.IsEnabled = option.Mode != _working.UiDensity;
        };

        save.Click += async (_, _) =>
        {
            if (density.SelectedItem is not UiDensityOption option || option.Mode == _working.UiDensity) return;
            _working = _working with { UiDensity = option.Mode };
            if (await SaveAsync()) save.IsEnabled = false;
        };

        panel.Children.Add(density);
        panel.Children.Add(description);
        panel.Children.Add(save);
        panel.Children.Add(new TextBlock
        {
            Text = "Density changes are applied only after Save. Microsoft-owned values are inherited from the active Windows App SDK; WinKero does not copy those measurements into its own design tokens.",
            Opacity = 0.62,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 680
        });
        return Scroll(panel);
    }

    private FrameworkElement BuildColorsPage()
    {
        var panel = PagePanel("Colors", "Keep separate terminal palettes for dark and light appearance.");
        var options = new[] { "Campbell", "Campbell Light", "One Half Dark", "One Half Light", "Tango Dark", "Tango Light" };
        panel.Children.Add(SectionHeader("Dark theme"));
        var dark = Combo(options, _working.Themes.DarkThemeId);
        dark.SelectionChanged += async (_, _) => { if (dark.SelectedItem is string value) { _working = _working with { Themes = _working.Themes with { DarkThemeId = value } }; UpdatePreview(); await SaveAsync(); } };
        panel.Children.Add(dark);
        panel.Children.Add(SectionHeader("Light theme"));
        var light = Combo(options, _working.Themes.LightThemeId);
        light.SelectionChanged += async (_, _) => { if (light.SelectedItem is string value) { _working = _working with { Themes = _working.Themes with { LightThemeId = value } }; UpdatePreview(); await SaveAsync(); } };
        panel.Children.Add(light);
        panel.Children.Add(BuildPreview());
        return Scroll(panel);
    }

    private FrameworkElement BuildFontPage()
    {
        var panel = PagePanel("Font", "Shared font family/size plus editor and diff font weight.");
        panel.Children.Add(SectionHeader("Font family"));
        var family = new AutoSuggestBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Text = _working.FontFamily,
            ItemsSource = new[] { "JetBrains Mono", "Cascadia Mono", "Cascadia Code", "Consolas", "Courier New" },
            PlaceholderText = "Monospace font family"
        };
        family.LostFocus += async (_, _) =>
        {
            var value = string.IsNullOrWhiteSpace(family.Text) ? _working.FontFamily : family.Text.Trim();
            _working = _working with { FontFamily = value };
            UpdatePreview();
            await SaveAsync();
        };
        family.SuggestionChosen += (_, e) => { if (e.SelectedItem is string value) family.Text = value; };
        panel.Children.Add(family);

        panel.Children.Add(SectionHeader("Font size"));
        var size = new NumberBox { Value = _working.FontSize, Minimum = 8, Maximum = 32, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, SmallChange = 1 };
        size.ValueChanged += async (_, e) => { if (!double.IsNaN(e.NewValue)) { _working = _working with { FontSize = e.NewValue }; UpdatePreview(); await SaveAsync(); } };
        panel.Children.Add(size);

        panel.Children.Add(SectionHeader("Font weight (editor and diff)"));
        var weight = Combo(Enum.GetValues<FontWeightChoice>(), _working.FontWeight);
        weight.SelectionChanged += async (_, _) => { if (weight.SelectedItem is FontWeightChoice value) { _working = _working with { FontWeight = value }; UpdatePreview(); await SaveAsync(); } };
        panel.Children.Add(weight);
        panel.Children.Add(new TextBlock { Text = "The pinned native Windows Terminal HWND bridge exposes live font family and size, but not font weight. WinKero does not fake a terminal weight control; this setting applies to the editor, diff viewer, and preview.", Opacity = 0.62, TextWrapping = TextWrapping.Wrap, MaxWidth = 680 });
        panel.Children.Add(BuildPreview());
        return Scroll(panel);
    }

    private FrameworkElement BuildSidebarPage()
    {
        var panel = PagePanel("Sidebar", "Windows 11 Default and Compact use the native WinUI typography ramp. The numeric sidebar override remains available only for the Original (v0.1.1) compatibility profile.");
        panel.Children.Add(SectionHeader("Legacy sidebar font size"));
        var size = new NumberBox
        {
            Value = _working.SidebarFontSize,
            Minimum = 9,
            Maximum = 18,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            SmallChange = 1,
            IsEnabled = _working.UiDensity == UiDensityMode.Legacy
        };
        size.ValueChanged += async (_, e) => { if (!double.IsNaN(e.NewValue)) { _working = _working with { SidebarFontSize = e.NewValue }; await SaveAsync(); } };
        panel.Children.Add(size);
        var note = new TextBlock
        {
            Text = _working.UiDensity == UiDensityMode.Legacy
                ? "Original uses this value to preserve the pre-design-system sidebar sizing controls."
                : "Default/Compact intentionally ignore this override so Microsoft typography resources remain authoritative.",
            Style = WinKeroUi.Style("CaptionTextBlockStyle"),
            Opacity = 0.7,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 680
        };
        panel.Children.Add(note);
        return Scroll(panel);
    }

    private FrameworkElement BuildTerminalPage()
    {
        var panel = PagePanel("Terminal", "Windows Terminal-style shell profiles plus cursor and restore behavior.");
        panel.Children.Add(SectionHeader("Default profile"));
        var defaults = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = _services.ShellProfiles.AllProfiles.Where(p => p.IsAvailable).ToArray(), DisplayMemberPath = nameof(ShellProfile.DisplayName) };
        defaults.SelectedItem = _services.ShellProfiles.AllProfiles.FirstOrDefault(p => p.Id == _working.DefaultShellProfileId) ?? _services.ShellProfiles.DefaultProfile;
        defaults.SelectionChanged += async (_, _) => { if (defaults.SelectedItem is ShellProfile profile) { _working = _working with { DefaultShellProfileId = profile.Id }; await SaveAsync(); } };
        panel.Children.Add(defaults);

        panel.Children.Add(SectionHeader("Shell profiles"));
        panel.Children.Add(BuildProfileManager());
        var add = new Button { Content = "Add profile", HorizontalAlignment = HorizontalAlignment.Left };
        add.Click += async (_, _) => await AddCustomProfileAsync();
        panel.Children.Add(add);

        panel.Children.Add(SectionHeader("Cursor"));
        var cursor = Combo(Enum.GetValues<CursorShape>(), _working.CursorShape);
        cursor.SelectionChanged += async (_, _) => { if (cursor.SelectedItem is CursorShape value) { _working = _working with { CursorShape = value }; UpdatePreview(); await SaveAsync(); } };
        panel.Children.Add(cursor);
        var blink = new ToggleSwitch { Header = "Blink cursor", IsOn = _working.BlinkCursor };
        blink.Toggled += async (_, _) => { _working = _working with { BlinkCursor = blink.IsOn }; UpdatePreview(); await SaveAsync(); };
        panel.Children.Add(blink);
        var history = new ToggleSwitch { Header = "Restore session history on relaunch", IsOn = _working.RestoreSessionHistory };
        history.Toggled += async (_, _) => { _working = _working with { RestoreSessionHistory = history.IsOn }; await SaveAsync(); };
        panel.Children.Add(history);
        panel.Children.Add(new TextBlock { Text = "Restored history can contain secrets printed by terminal programs. WinKero bounds retained history per terminal and globally.", Opacity = 0.65, TextWrapping = TextWrapping.Wrap, MaxWidth = 680 });
        panel.Children.Add(BuildPreview());
        return Scroll(panel);
    }

    private FrameworkElement BuildTextEditingPage()
    {
        var panel = PagePanel("Text Editing", "WinKero's editor stays intentionally lightweight.");
        var wrap = new ToggleSwitch { Header = "Wrap lines to editor width", IsOn = _working.WrapEditorLines };
        wrap.Toggled += async (_, _) => { _working = _working with { WrapEditorLines = wrap.IsOn }; await SaveAsync(); };
        panel.Children.Add(wrap);
        return Scroll(panel);
    }

    private FrameworkElement BuildProfileManager()
    {
        var host = new StackPanel { Spacing = 4 };
        var profiles = _services.ShellProfiles.AllProfiles.ToArray();
        foreach (var (profile, index) in profiles.Select((p, i) => (p, i)))
        {
            var row = new Grid { ColumnSpacing = WinKeroUi.SpaceS, Padding = new Thickness(WinKeroUi.SpaceS), CornerRadius = new CornerRadius(4), Background = (Brush)Application.Current.Resources["WinKeroPaneBrush"] };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { Spacing = 1 };
            text.Children.Add(new TextBlock { Text = profile.DisplayName, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text = profile.IsAvailable ? $"{profile.Source} · {profile.ExecutablePath}" : $"Unavailable · {profile.ExecutablePath}", Opacity = 0.62, Style = WinKeroUi.Style("CaptionTextBlockStyle"), TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(text);
            var visible = new ToggleSwitch { IsOn = profile.ShowInProfileMenu, OffContent = "Hidden", OnContent = "Shown", Tag = profile };
            visible.Toggled += async (_, _) => await UpdateProfilePreferenceAsync(profile, visible.IsOn, profile.SortOrder);
            Grid.SetColumn(visible, 1); row.Children.Add(visible);
            var up = new Button { Content = "↑", IsEnabled = index > 0, Tag = profile };
            WinKeroUi.ConfigureIconButton(up, "Move profile up", _working, 32, 0, new Thickness(0));
            up.Click += async (_, _) => await MoveProfileAsync(profile, -1);
            Grid.SetColumn(up, 2); row.Children.Add(up);
            var more = new DropDownButton { Content = new SymbolIcon(Symbol.More) };
            WinKeroUi.ConfigureDropDownButton(more, _working, 38, 0, new Thickness(0));
            var menu = new MenuFlyout();
            var makeDefault = new MenuFlyoutItem { Text = "Set as Default", IsEnabled = profile.IsAvailable && profile.Id != _working.DefaultShellProfileId };
            makeDefault.Click += async (_, _) => { _working = _working with { DefaultShellProfileId = profile.Id }; await SaveAsync(rebuildTerminalPage: true); };
            menu.Items.Add(makeDefault);
            var inspect = new MenuFlyoutItem { Text = profile.Source == ShellProfileSource.Custom ? "Edit…" : "Details…" };
            inspect.Click += async (_, _) => { if (profile.Source == ShellProfileSource.Custom) await EditCustomProfileAsync(profile); else await ShowDetectedProfileAsync(profile); };
            menu.Items.Add(inspect);
            if (profile.Source == ShellProfileSource.Custom)
            {
                var remove = new MenuFlyoutItem { Text = "Delete", Icon = new SymbolIcon(Symbol.Delete) };
                remove.Click += async (_, _) => await DeleteCustomProfileAsync(profile);
                menu.Items.Add(new MenuFlyoutSeparator()); menu.Items.Add(remove);
            }
            more.Flyout = menu;
            Grid.SetColumn(more, 3); row.Children.Add(more);
            host.Children.Add(row);
        }
        return host;
    }

    private async Task UpdateProfilePreferenceAsync(ShellProfile profile, bool visible, int sortOrder)
    {
        var prefs = _working.ShellProfilePreferences.Where(p => !string.Equals(p.ProfileId, profile.Id, StringComparison.OrdinalIgnoreCase)).ToList();
        prefs.Add(new ShellProfilePreference(profile.Id, visible, sortOrder));
        _working = _working with { ShellProfilePreferences = prefs };
        await SaveAsync();
    }

    private async Task MoveProfileAsync(ShellProfile profile, int delta)
    {
        var peers = _services.ShellProfiles.AllProfiles.Where(p => p.Source == profile.Source).OrderBy(p => p.SortOrder).ThenBy(p => p.DisplayName).ToList();
        var index = peers.FindIndex(p => p.Id == profile.Id);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= peers.Count) return;
        (peers[index], peers[target]) = (peers[target], peers[index]);
        var prefs = _working.ShellProfilePreferences.Where(p => !peers.Any(x => string.Equals(x.Id, p.ProfileId, StringComparison.OrdinalIgnoreCase))).ToList();
        for (var i = 0; i < peers.Count; i++) prefs.Add(new ShellProfilePreference(peers[i].Id, peers[i].ShowInProfileMenu, (i + 1) * 10));
        _working = _working with { ShellProfilePreferences = prefs };
        await SaveAsync(rebuildTerminalPage: true);
    }

    private async Task AddCustomProfileAsync()
    {
        var profile = new ShellProfile { Id = $"custom:{Guid.NewGuid():N}", DisplayName = "Custom Shell", ExecutablePath = string.Empty, Source = ShellProfileSource.Custom, SupportsElevation = true, SortOrder = 100 };
        var edited = await ShowCustomProfileEditorAsync(profile, isNew: true);
        if (edited is null) return;
        var custom = _working.CustomShellProfiles.ToList(); custom.Add(edited);
        _working = _working with { CustomShellProfiles = custom };
        await SaveAsync(rebuildTerminalPage: true);
    }

    private async Task EditCustomProfileAsync(ShellProfile profile)
    {
        var edited = await ShowCustomProfileEditorAsync(profile, isNew: false);
        if (edited is null) return;
        var custom = _working.CustomShellProfiles.Select(p => p.Id == profile.Id ? edited : p).ToList();
        _working = _working with { CustomShellProfiles = custom };
        await SaveAsync(rebuildTerminalPage: true);
    }

    private async Task DeleteCustomProfileAsync(ShellProfile profile)
    {
        var confirm = new ContentDialog { XamlRoot = _root.XamlRoot, Title = "Delete shell profile?", Content = $"Delete {profile.DisplayName} from WinKero? The shell installation itself is not changed.", PrimaryButtonText = "Delete", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        var custom = _working.CustomShellProfiles.Where(p => p.Id != profile.Id).ToList();
        _working = _working with { CustomShellProfiles = custom, DefaultShellProfileId = _working.DefaultShellProfileId == profile.Id ? ShellProfileService.WindowsPowerShell51Id : _working.DefaultShellProfileId };
        await SaveAsync(rebuildTerminalPage: true);
    }

    private async Task<ShellProfile?> ShowCustomProfileEditorAsync(ShellProfile profile, bool isNew)
    {
        var name = new TextBox { Header = "Name", Text = profile.DisplayName };
        var executable = new TextBox { Header = "Executable", Text = profile.ExecutablePath, HorizontalAlignment = HorizontalAlignment.Stretch };
        var browseExe = new Button { Content = "Browse…", HorizontalAlignment = HorizontalAlignment.Left };
        browseExe.Click += async (_, _) => { var picked = await PickExecutableAsync(); if (picked is not null) executable.Text = picked; };
        var args = new TextBox { Header = "Arguments — one argument per line", Text = string.Join(Environment.NewLine, profile.Arguments), AcceptsReturn = true, Height = 96, TextWrapping = TextWrapping.NoWrap };
        var startPolicy = Combo(Enum.GetValues<StartingDirectoryPolicy>(), profile.StartingDirectoryPolicy);
        var cwd = new TextBox { Header = "Custom starting directory", Text = profile.CustomStartingDirectory ?? string.Empty, IsEnabled = profile.StartingDirectoryPolicy == StartingDirectoryPolicy.Custom };
        startPolicy.SelectionChanged += (_, _) => cwd.IsEnabled = startPolicy.SelectedItem is StartingDirectoryPolicy.Custom;
        var env = new TextBox { Header = "Environment overrides — KEY=VALUE, one per line", Text = string.Join(Environment.NewLine, profile.EnvironmentOverrides.Select(x => $"{x.Key}={x.Value}")), AcceptsReturn = true, Height = 110, TextWrapping = TextWrapping.NoWrap };
        var icon = new TextBox { Header = "Icon path (optional)", Text = profile.IconSource ?? string.Empty };
        var elevation = new CheckBox { Content = "Allow Administrator launch mode", IsChecked = profile.SupportsElevation };
        var error = new InfoBar { Severity = InfoBarSeverity.Error, IsOpen = false };
        var stack = new StackPanel { Spacing = 8, Width = 620, Children = { name, executable, browseExe, args, new TextBlock { Text = "Starting directory policy", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, startPolicy, cwd, env, icon, elevation, error } };
        var dialog = new ContentDialog { XamlRoot = _root.XamlRoot, Title = isNew ? "Add Shell Profile" : "Edit Shell Profile", Content = new ScrollViewer { Content = stack, MaxHeight = 560 }, PrimaryButtonText = "Save", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            var deferral = e.GetDeferral();
            var candidate = BuildCustomProfile(profile, name.Text, executable.Text, args.Text, startPolicy.SelectedItem is StartingDirectoryPolicy p ? p : StartingDirectoryPolicy.Inherit, cwd.Text, env.Text, icon.Text, elevation.IsChecked == true, out var parseError);
            string? validationError = null;
            if (parseError is not null || candidate is null || !ShellProfileService.ValidateCustomProfile(candidate, out validationError))
            {
                e.Cancel = true; error.Title = "Profile is not valid"; error.Message = parseError ?? validationError ?? "Unknown validation error."; error.IsOpen = true;
            }
            deferral.Complete();
        };
        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary) return null;
        return BuildCustomProfile(profile, name.Text, executable.Text, args.Text, startPolicy.SelectedItem is StartingDirectoryPolicy policy ? policy : StartingDirectoryPolicy.Inherit, cwd.Text, env.Text, icon.Text, elevation.IsChecked == true, out _);
    }

    private static ShellProfile? BuildCustomProfile(ShellProfile original, string name, string executable, string argumentLines, StartingDirectoryPolicy policy, string customDirectory, string environmentLines, string icon, bool elevation, out string? error)
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in environmentLines.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = raw.IndexOf('=');
            if (equals <= 0) { error = $"Environment entry '{raw}' must use KEY=VALUE format."; return null; }
            environment[raw[..equals].Trim()] = raw[(equals + 1)..];
        }
        error = null;
        return original with
        {
            DisplayName = name.Trim(),
            ExecutablePath = Environment.ExpandEnvironmentVariables(executable.Trim()),
            Arguments = argumentLines.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            StartingDirectoryPolicy = policy,
            CustomStartingDirectory = policy == StartingDirectoryPolicy.Custom ? customDirectory.Trim() : null,
            EnvironmentOverrides = environment,
            IconSource = string.IsNullOrWhiteSpace(icon) ? null : icon.Trim(),
            SupportsElevation = elevation,
            Source = ShellProfileSource.Custom,
            IsAutoDetected = false,
            IsAvailable = true
        };
    }

    private async Task ShowDetectedProfileAsync(ShellProfile profile)
    {
        var details = $"Name: {profile.DisplayName}\nSource: {profile.Source}\nExecutable: {profile.ExecutablePath}\nArguments: {string.Join(" ", profile.Arguments)}\nAvailable: {profile.IsAvailable}\nAdministrator mode: {profile.SupportsElevation}";
        await new ContentDialog { XamlRoot = _root.XamlRoot, Title = "Shell Profile Details", Content = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true }, CloseButtonText = "Close" }.ShowAsync();
    }

    private async Task<string?> PickExecutableAsync()
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".exe"); picker.FileTypeFilter.Add(".cmd"); picker.FileTypeFilter.Add(".bat"); picker.FileTypeFilter.Add(".com");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        return (await picker.PickSingleFileAsync())?.Path;
    }

    private async Task ResetAsync()
    {
        var confirm = new ContentDialog { XamlRoot = _root.XamlRoot, Title = "Reset WinKero settings?", Content = "This resets appearance, terminal, editor, and custom shell profiles. Projects and files are not deleted.", PrimaryButtonText = "Reset", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        await _services.ResetSettingsAsync();
        _working = _services.Settings;
        ApplyTheme();
        _app.ApplyUiDensity(_working.UiDensity);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        _navigation.SelectedItem = _navigation.MenuItems[0];
    }

    private async Task<bool> SaveAsync(bool rebuildTerminalPage = false)
    {
        if (_loading) return false;
        _loading = true;
        try
        {
            await _services.UpdateSettingsAsync(_working);
            _working = _services.Settings;
            _app.ApplyApplicationTheme(_working.Appearance);
            _app.ApplyUiDensity(_working.UiDensity);
            SettingsChanged?.Invoke(this, EventArgs.Empty);
            if (rebuildTerminalPage && (_navigation.SelectedItem as NavigationViewItem)?.Tag as string == "Terminal") _navigation.Content = BuildTerminalPage();
            return true;
        }
        catch (Exception ex)
        {
            await new ContentDialog { XamlRoot = _root.XamlRoot, Title = "Could not save settings", Content = ex.Message, CloseButtonText = "Close" }.ShowAsync();
            return false;
        }
        finally { _loading = false; }
    }

    private void ApplyTheme()
    {
        _root.RequestedTheme = _working.Appearance switch { AppearanceMode.Light => ElementTheme.Light, AppearanceMode.Dark => ElementTheme.Dark, _ => ElementTheme.Default };
        _app.ApplyApplicationTheme(_working.Appearance);
        UpdatePreview();
    }

    private Border BuildPreview()
    {
        _preview.Text = "PS C:\\Code\\WinKero> dotnet build\nBuild succeeded.\nPS C:\\Code\\WinKero> █";
        _preview.TextWrapping = TextWrapping.NoWrap;
        _preview.Margin = new Thickness(16);
        UpdatePreview();
        return new Border { Margin = new Thickness(0, WinKeroUi.SpaceL, 0, 0), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = (Brush)Application.Current.Resources["WinKeroBorderBrush"], Background = (Brush)Application.Current.Resources["WinKeroTerminalBrush"], Child = _preview };
    }

    private void UpdatePreview()
    {
        _preview.FontFamily = new FontFamily(_working.FontFamily);
        _preview.FontSize = _working.FontSize;
        _preview.FontWeight = _working.FontWeight switch
        {
            FontWeightChoice.Light => Microsoft.UI.Text.FontWeights.Light,
            FontWeightChoice.Medium => Microsoft.UI.Text.FontWeights.Medium,
            FontWeightChoice.SemiBold => Microsoft.UI.Text.FontWeights.SemiBold,
            FontWeightChoice.Bold => Microsoft.UI.Text.FontWeights.Bold,
            _ => Microsoft.UI.Text.FontWeights.Normal
        };
        if (_preview.Text.Length > 0)
        {
            var cursor = _working.CursorShape switch { CursorShape.Bar => "│", CursorShape.Underline => "_", _ => "█" };
            var lines = _preview.Text.Split('\n');
            if (lines.Length > 0) { lines[^1] = lines[^1].TrimEnd('█', '│', '_', ' ') + " " + cursor; _preview.Text = string.Join("\n", lines); }
        }
    }

    private sealed record UiDensityOption(UiDensityMode Mode, string Label, string Description);

    private static StackPanel PagePanel(string title, string description)
    {
        var panel = new StackPanel { Spacing = WinKeroUi.SpaceM, Padding = new Thickness(WinKeroUi.SpaceXl, WinKeroUi.SpaceS, WinKeroUi.SpaceXl, WinKeroUi.SpaceXl), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(new TextBlock { Text = title, Style = WinKeroUi.Style("TitleTextBlockStyle") });
        panel.Children.Add(new TextBlock { Text = description, Style = WinKeroUi.Style("BodyTextBlockStyle"), Opacity = 0.72, TextWrapping = TextWrapping.Wrap });
        return panel;
    }

    private static TextBlock SectionHeader(string text)
        => new() { Text = text, Style = WinKeroUi.Style("BodyStrongTextBlockStyle"), Margin = new Thickness(0, WinKeroUi.SpaceL, 0, 0) };
    private static ScrollViewer Scroll(UIElement content) => new() { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    private static ComboBox Combo<T>(IEnumerable<T> values, T selected)
    {
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var value in values) box.Items.Add(value);
        box.SelectedItem = selected;
        return box;
    }
}
