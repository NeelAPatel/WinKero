using System.Diagnostics;

namespace WinKero.SmokeTests;

internal static class Program
{
    private static readonly string ExpectedVersionPrefix = GetExpectedVersionPrefix();
    private static string GetExpectedVersionPrefix()
    {
        var version = typeof(Program).Assembly.GetName().Version
            ?? throw new InvalidOperationException(
                "Smoke test assembly has no version.");

        return $"{version.Major}.{version.Minor}.{version.Build}";
    }
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var publishDirectory = ResolvePublishDirectory(args);
            if (publishDirectory is null || !Directory.Exists(publishDirectory))
            {
                Console.WriteLine("SKIP published-layout smoke: no publish directory was supplied or found.");
                Console.WriteLine("Run scripts/Build.ps1 -Configuration Release -Publish, then pass --published <path>.");
                return 0;
            }

            ValidatePublishedLayout(publishDirectory);
            Console.WriteLine($"PASS published layout: {publishDirectory}");

            if (!ShouldLaunch(args))
            {
                Console.WriteLine("SKIP interactive launch smoke. Pass --launch or set WINKERO_SMOKE_LAUNCH=1 on an interactive Windows session.");
                return 0;
            }

            await ValidateInteractiveLaunchAsync(publishDirectory);
            Console.WriteLine("PASS interactive launch: WinKero remained alive and created a top-level window.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL smoke: {ex.Message}");
            return 1;
        }
    }

    private static string? ResolvePublishDirectory(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], "--published", StringComparison.OrdinalIgnoreCase))
                return Path.GetFullPath(args[i + 1]);

        var fromEnvironment = Environment.GetEnvironmentVariable("WINKERO_PUBLISH_DIR");
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) return Path.GetFullPath(fromEnvironment);

        var root = FindRepositoryRoot(AppContext.BaseDirectory);
        var conventional = root is null ? null : Path.Combine(root, "artifacts", "publish", "win-x64");
        return conventional is not null && Directory.Exists(conventional) ? conventional : null;
    }

    private static string? FindRepositoryRoot(string start)
    {
        var current = new DirectoryInfo(start);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "WinKero.slnx"))) return current.FullName;
            current = current.Parent;
        }
        return null;
    }

    private static void ValidatePublishedLayout(string publishDirectory)
    {
        var required = new[]
        {
            Path.Combine(publishDirectory, "WinKero.exe"),
            Path.Combine(publishDirectory, "helpers", "process", "WinKero.ProcessHost.exe"),
            Path.Combine(publishDirectory, "helpers", "elevated", "WinKero.ElevatedHost.exe")
        };

        foreach (var path in required)
            if (!File.Exists(path)) throw new FileNotFoundException($"Required published executable is missing: {path}", path);

        var version = FileVersionInfo.GetVersionInfo(required[0]).FileVersion;
        if (string.IsNullOrWhiteSpace(version) || !version.StartsWith(ExpectedVersionPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException($"WinKero.exe file version '{version ?? "<missing>"}' does not begin with {ExpectedVersionPrefix}.");

        var forbidden = Directory.EnumerateFiles(publishDirectory, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path).Contains("WebView", StringComparison.OrdinalIgnoreCase)
                        || Path.GetFileName(path).Contains("xterm", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (forbidden.Length > 0)
            throw new InvalidOperationException("Published layout unexpectedly contains a web-terminal dependency: " + string.Join(", ", forbidden.Select(Path.GetFileName)));
    }

    private static bool ShouldLaunch(string[] args)
        => args.Any(x => string.Equals(x, "--launch", StringComparison.OrdinalIgnoreCase))
           || string.Equals(Environment.GetEnvironmentVariable("WINKERO_SMOKE_LAUNCH"), "1", StringComparison.Ordinal);

    private static async Task ValidateInteractiveLaunchAsync(string publishDirectory)
    {
        if (!Environment.UserInteractive)
            throw new InvalidOperationException("Interactive launch smoke requires an interactive Windows user session.");

        var executable = Path.Combine(publishDirectory, "WinKero.exe");
        using var process = Process.Start(new ProcessStartInfo(executable)
        {
            WorkingDirectory = publishDirectory,
            UseShellExecute = false
        }) ?? throw new InvalidOperationException("Process.Start returned null for WinKero.exe.");

        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < deadline)
            {
                if (process.HasExited)
                    throw new InvalidOperationException($"WinKero exited during startup with code {process.ExitCode}.");

                process.Refresh();
                if (process.MainWindowHandle != IntPtr.Zero) return;
                await Task.Delay(200);
            }
            throw new TimeoutException("WinKero did not expose a top-level window within 15 seconds.");
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); } catch { }
        }
    }
}
