using WinKero.Core.Editor;
using WinKero.Core.Git;
using WinKero.Core.Models;
using WinKero.Core.Services;
using WinKero.Core.Terminal;
using WinKero.Terminal.Native;

namespace WinKero.App.Services;

public sealed class AppServices
{
    private AtomicJsonStore<AppSettings>? _settingsStore;
    private AtomicJsonStore<AppState>? _stateStore;
    private readonly SemaphoreSlim _stateSaveGate = new(1, 1);
    private readonly object _logGate = new();
    private CancellationTokenSource? _stateSaveDelay;

    public string DataRoot { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinKero");
    public string HistoryRoot => Path.Combine(DataRoot, "history");
    public string LaunchRoot => Path.Combine(DataRoot, "launch");
    public string LogRoot => Path.Combine(DataRoot, "logs");
    public string ProcessHostPath => ResolveHelperPath("process", "WinKero.ProcessHost.exe");
    public string ElevatedHostPath => ResolveHelperPath("elevated", "WinKero.ElevatedHost.exe");

    public AppSettings Settings { get; private set; } = AppSettings.CreateDefault();
    public AppState State { get; set; } = new();
    public EffectiveShellProfiles ShellProfiles { get; private set; } = new([], [], new ShellProfile { Id = ShellProfileService.WindowsPowerShell51Id, DisplayName = "Windows PowerShell 5.1", ExecutablePath = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", Source = ShellProfileSource.BuiltIn });
    public WindowsShellDiscoveryService ShellDiscovery { get; } = new();
    public GitService Git { get; } = new(new ProcessGitCommandRunner());
    public EditorDocumentService Editor { get; } = new();
    public WindowsProcessTreeService Processes { get; } = new();

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        WinKero.App.StartupTrace.Mark("InitializeAsync ENTER");

        WinKero.App.StartupTrace.Mark("Create data directories START");
        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(HistoryRoot);
        Directory.CreateDirectory(LaunchRoot);
        Directory.CreateDirectory(LogRoot);
        WinKero.App.StartupTrace.Mark("Create data directories END");

        WinKero.App.StartupTrace.Mark("CleanupStaleLaunchDescriptors START");
        CleanupStaleLaunchDescriptors();
        WinKero.App.StartupTrace.Mark("CleanupStaleLaunchDescriptors END");

        WinKero.App.StartupTrace.Mark("Create settings/state stores START");
        _settingsStore = new(
            Path.Combine(DataRoot, "settings.json"),
            AppSettings.CreateDefault,
            SettingsService.MigrateAndValidate);

        _stateStore = new(
            Path.Combine(DataRoot, "state.json"),
            () => new AppState(),
            StatePersistenceService.MigrateAndValidate);
        WinKero.App.StartupTrace.Mark("Create settings/state stores END");

        WinKero.App.StartupTrace.Mark("settings.json LoadAsync START");
        Settings = await _settingsStore.LoadAsync(cancellationToken);
        WinKero.App.StartupTrace.Mark("settings.json LoadAsync END");

        WinKero.App.StartupTrace.Mark("TerminalHistoryFileStore.PruneDirectory START");
        TerminalHistoryFileStore.PruneDirectory(
            HistoryRoot,
            Settings.MaxHistoryBytesGlobal);
        WinKero.App.StartupTrace.Mark("TerminalHistoryFileStore.PruneDirectory END");

        WinKero.App.StartupTrace.Mark("state.json LoadAsync START");
        State = await _stateStore.LoadAsync(cancellationToken);
        WinKero.App.StartupTrace.Mark("state.json LoadAsync END");

        WinKero.App.StartupTrace.Mark("RefreshShellProfilesAsync START");
        await RefreshShellProfilesAsync(cancellationToken);
        WinKero.App.StartupTrace.Mark("RefreshShellProfilesAsync END");

        WinKero.App.StartupTrace.Mark("InitializeAsync EXIT");
    }

    public async Task RefreshShellProfilesAsync(CancellationToken cancellationToken = default)
    {
        WinKero.App.StartupTrace.Mark("ShellDiscovery.DiscoverAsync START");
        var detected = await ShellDiscovery.DiscoverAsync(cancellationToken);
        WinKero.App.StartupTrace.Mark("ShellDiscovery.DiscoverAsync END");

        WinKero.App.StartupTrace.Mark("ShellProfileService.ResolveEffectiveProfiles START");
        ShellProfiles = ShellProfileService.ResolveEffectiveProfiles(detected, Settings);
        WinKero.App.StartupTrace.Mark("ShellProfileService.ResolveEffectiveProfiles END");
    }

    public async Task UpdateSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        Settings = SettingsService.Validate(settings);
        if (_settingsStore is null) throw new InvalidOperationException("Services are not initialized.");
        await _settingsStore.SaveAsync(Settings, cancellationToken);
        await RefreshShellProfilesAsync(cancellationToken);
    }

    public async Task ResetSettingsAsync(CancellationToken cancellationToken = default) => await UpdateSettingsAsync(AppSettings.CreateDefault(), cancellationToken);

    public async Task SaveStateDebouncedAsync()
    {
        _stateSaveDelay?.Cancel();
        _stateSaveDelay?.Dispose();
        _stateSaveDelay = new CancellationTokenSource();
        var token = _stateSaveDelay.Token;
        try
        {
            await Task.Delay(250, token);
            await _stateSaveGate.WaitAsync(token);
            try
            {
                if (_stateStore is not null) await _stateStore.SaveAsync(State, token);
            }
            finally { _stateSaveGate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public async Task SaveStateImmediateAsync(CancellationToken cancellationToken = default)
    {
        _stateSaveDelay?.Cancel();
        _stateSaveDelay?.Dispose();
        _stateSaveDelay = null;
        await _stateSaveGate.WaitAsync(cancellationToken);
        try
        {
            if (_stateStore is not null) await _stateStore.SaveAsync(State, cancellationToken);
        }
        finally { _stateSaveGate.Release(); }
    }

    public void LogError(string category, Exception exception) => LogError(category, exception.ToString());

    public void LogError(string category, string message)
    {
        try
        {
            Directory.CreateDirectory(LogRoot);
            var path = Path.Combine(LogRoot, $"winkero-{DateTime.UtcNow:yyyyMMdd}.log");
            var line = $"[{DateTimeOffset.Now:O}] ERROR [{category}] {message}{Environment.NewLine}";
            lock (_logGate) File.AppendAllText(path, line);
            PruneLogs();
        }
        catch { }
    }

    private void PruneLogs()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(LogRoot, "winkero-*.log").Select(path => new FileInfo(path)).OrderByDescending(file => file.CreationTimeUtc).Skip(14))
                file.Delete();
        }
        catch { }
    }

    public bool IsGitAvailable()
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git.exe", "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
            process?.WaitForExit(1500);
            return process is { ExitCode: 0 };
        }
        catch { return false; }
    }

    private static string ResolveHelperPath(string helperDirectory, string executableName)
    {
        var published = Path.Combine(AppContext.BaseDirectory, "helpers", helperDirectory, executableName);
        if (File.Exists(published)) return published;

        // Developer builds place sibling projects in their own output trees. Keeping the root-level
        // fallback makes F5/debug layouts usable when a post-build copy is configured manually.
        return Path.Combine(AppContext.BaseDirectory, executableName);
    }

    private void CleanupStaleLaunchDescriptors()
    {
        if (!Directory.Exists(LaunchRoot)) return;
        foreach (var file in Directory.EnumerateFiles(LaunchRoot, "launch-*.json"))
        {
            try { if (File.GetCreationTimeUtc(file) < DateTime.UtcNow.AddHours(-1)) File.Delete(file); } catch { }
        }
    }
}


