using Microsoft.UI.Xaml;
using WinKero.Core.Models;
using WinKero.Core.Services;
using WinKero.App.Services;

namespace WinKero.App;

public partial class App : Application
{
    private readonly List<MainWindow> _windows = [];
    public AppServices Services { get; } = new();

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) => Services.LogError("UnhandledException", args.Exception);
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {

            await Services.InitializeAsync();
            var states = Services.State.Windows.Count == 0 ? [new WindowState()] : Services.State.Windows;
            foreach (var state in states) CreateWindow(state, activate: false);
            foreach (var window in _windows) window.Activate();
        }
        catch (Exception ex)
        {
            Services.LogError("Startup", ex);
            var emergency = CreateWindow(new WindowState(), activate: true);
            emergency.ShowStartupError(ex);
        }
    }

    public MainWindow CreateWindow(WindowState state, bool activate = true)
    {
        var window = new MainWindow(this, Services, state);
        _windows.Add(window);
        window.Closed += (_, _) => _windows.Remove(window);
        window.StateChanged += (_, _) => _ = PersistWindowStatesAsync();
        if (activate) window.Activate();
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

    public void ApplyApplicationTheme(AppearanceMode mode)
    {
        foreach (var window in _windows) window.ApplyAppearanceTheme(mode);
    }
}
