using Microsoft.UI.Xaml;
using WinKero.App.DesignSystem;
using WinKero.Core.Models;
using WinKero.Core.Services;
using WinKero.App.Services;

namespace WinKero.App;

public partial class App : Application
{
    private readonly List<MainWindow> _windows = [];
    private readonly List<WeakReference<FrameworkElement>> _densityRoots = [];
    public AppServices Services { get; } = new();

    public App()
    {
        StartupTrace.Mark("App ctor START");

        StartupTrace.Mark("App.InitializeComponent START");
        InitializeComponent();
        StartupTrace.Mark("App.InitializeComponent END");

        UnhandledException += (_, args) => Services.LogError("UnhandledException", args.Exception);

        StartupTrace.Mark("App ctor END");
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        StartupTrace.Mark("OnLaunched START");

        try
        {
            StartupTrace.Mark("Services.InitializeAsync START");
            await Services.InitializeAsync();
            StartupTrace.Mark("Services.InitializeAsync END");

            var states = Services.State.Windows.Count == 0
                ? [new WindowState()]
                : Services.State.Windows;

            StartupTrace.Mark("Create restored windows START");

            foreach (var state in states)
            {
                StartupTrace.Mark($"CreateWindow START state={state.Id}");
                CreateWindow(state, activate: false);
                StartupTrace.Mark($"CreateWindow END state={state.Id}");
            }

            StartupTrace.Mark("Create restored windows END");
            StartupTrace.Mark("Activate windows START");

            foreach (var window in _windows)
            {
                StartupTrace.Mark("Window.Activate START");
                window.Activate();
                StartupTrace.Mark("Window.Activate RETURNED");
            }

            StartupTrace.Mark("Activate windows END");
            StartupTrace.Mark("OnLaunched END");
        }
        catch (Exception ex)
        {
            StartupTrace.Mark(
                $"OnLaunched EXCEPTION {ex.GetType().Name}: {ex.Message}");

            Services.LogError("Startup", ex);

            var emergency = CreateWindow(new WindowState(), activate: true);
            emergency.ShowStartupError(ex);
        }
    }

    public MainWindow CreateWindow(WindowState state, bool activate = true)
    {
        StartupTrace.Mark($"MainWindow ctor START state={state.Id}");
        var window = new MainWindow(this, Services, state);
        StartupTrace.Mark($"MainWindow ctor END state={state.Id}");

        _windows.Add(window);

        window.Closed += (_, _) => _windows.Remove(window);
        window.StateChanged += (_, _) => _ = PersistWindowStatesAsync();

        if (window.Content is FrameworkElement root)
        {
            root.Loaded += (_, _) =>
                StartupTrace.Mark($"MainWindow Loaded state={state.Id}");
        }

        window.Activated += (_, args) =>
            StartupTrace.Mark(
                $"MainWindow Activated state={state.Id} activation={args.WindowActivationState}");

        if (activate)
        {
            StartupTrace.Mark($"CreateWindow immediate Activate START state={state.Id}");
            window.Activate();
            StartupTrace.Mark($"CreateWindow immediate Activate RETURNED state={state.Id}");
        }

        return window;
    }

    public async Task PrepareWindowCloseAsync(MainWindow closingWindow, WindowState closingSnapshot)
    {
        var snapshots = _windows.Select(window => window == closingWindow ? closingSnapshot : window.CaptureState()).ToList();
        var persisted = WindowClosePersistencePolicy.SelectPersistedWindows(snapshots, closingSnapshot.Id, closingSnapshot);
        Services.State = StatePersistenceService.MigrateAndValidate(new AppState { Windows = persisted });
        await Services.SaveStateImmediateAsync();
    }

    public async Task PersistWindowStatesAsync()
    {
        var state = new AppState { Windows = _windows.Select(w => w.CaptureState()).ToList() };
        Services.State = StatePersistenceService.MigrateAndValidate(state);
        await Services.SaveStateDebouncedAsync();
    }

    public void RegisterUiDensityRoot(FrameworkElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        PruneUiDensityRoots();

        if (!_densityRoots.Any(reference => reference.TryGetTarget(out var existing) && ReferenceEquals(existing, root)))
            _densityRoots.Add(new WeakReference<FrameworkElement>(root));

        UiDensityController.Apply(root, Services.Settings.UiDensity);
    }

    public void ApplyUiDensity(UiDensityMode mode)
    {
        for (var index = _densityRoots.Count - 1; index >= 0; index--)
        {
            if (!_densityRoots[index].TryGetTarget(out var root))
            {
                _densityRoots.RemoveAt(index);
                continue;
            }

            UiDensityController.Apply(root, mode);
        }

        foreach (var window in _windows) window.ApplyUiDensityMode(mode);
    }

    private void PruneUiDensityRoots()
        => _densityRoots.RemoveAll(reference => !reference.TryGetTarget(out _));

    public void ApplyApplicationTheme(AppearanceMode mode)
    {
        foreach (var window in _windows) window.ApplyAppearanceTheme(mode);
    }
}



