using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using WinKero.Core.Models;
using WinKero.Core.Services;

namespace WinKero.Terminal.Native;

public sealed class WindowsShellDiscoveryService
{
    public async Task<IReadOnlyList<ShellProfile>> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        var profiles = new List<ShellProfile>();
        AddIfPresent(profiles, CreateWindowsPowerShellProfile());
        AddIfPresent(profiles, CreateCommandPromptProfile());
        AddIfPresent(profiles, CreatePowerShell7Profile());
        AddIfPresent(profiles, CreateGitBashProfile());
        profiles.AddRange(await DiscoverWslProfilesAsync(cancellationToken).ConfigureAwait(false));
        profiles.AddRange(await DiscoverVisualStudioProfilesAsync(cancellationToken).ConfigureAwait(false));
        return profiles.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(p => p.SortOrder).ThenBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static ShellProfile CreateWslProfile(string distribution) => new()
    {
        Id = $"wsl:{Slug(distribution)}", DisplayName = distribution, ExecutablePath = ResolvePath("wsl.exe") ?? "wsl.exe",
        Arguments = ["-d", distribution], Source = ShellProfileSource.Wsl, IsAutoDetected = true, SupportsElevation = false,
        WslDistributionName = distribution, SortOrder = 50
    };

    public static IReadOnlyList<string> ParseWslDistributionList(string output) => output.Replace("\0", string.Empty, StringComparison.Ordinal)
        .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static ShellProfile CreateWindowsPowerShellProfile()
    {
        var systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var exe = Path.Combine(systemRoot, "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
        return Basic(ShellProfileService.WindowsPowerShell51Id, "Windows PowerShell 5.1", exe, 20);
    }

    private static ShellProfile CreateCommandPromptProfile() => Basic(ShellProfileService.CommandPromptId, "Command Prompt", Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(Environment.SystemDirectory, "cmd.exe"), 30);

    private static ShellProfile CreatePowerShell7Profile()
    {
        var exe = ResolvePath("pwsh.exe") ?? FirstExisting(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "pwsh.exe"));
        return Basic(ShellProfileService.PowerShell7Id, "PowerShell 7", exe ?? "pwsh.exe", 10) with { IsAvailable = exe is not null };
    }

    private static ShellProfile CreateGitBashProfile()
    {
        var exe = ResolvePath("bash.exe");
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        exe = FirstExisting(exe, Path.Combine(programFiles, "Git", "bin", "bash.exe"), Path.Combine(programFilesX86, "Git", "bin", "bash.exe"));
        return Basic(ShellProfileService.GitBashId, "Git Bash", exe ?? "bash.exe", 40) with { Source = ShellProfileSource.Detected, IsAutoDetected = true, IsAvailable = exe is not null, Arguments = ["--login", "-i"] };
    }

    private static ShellProfile Basic(string id, string name, string exe, int order) => new()
    {
        Id = id, DisplayName = name, ExecutablePath = exe, Source = ShellProfileSource.BuiltIn, IsAutoDetected = true,
        IsAvailable = File.Exists(exe) || ResolvePath(exe) is not null, SupportsElevation = true, SortOrder = order
    };

    private static void AddIfPresent(List<ShellProfile> target, ShellProfile profile)
    {
        if (profile.IsAvailable || profile.Id is ShellProfileService.WindowsPowerShell51Id or ShellProfileService.CommandPromptId) target.Add(profile);
    }

    private async Task<IReadOnlyList<ShellProfile>> DiscoverWslProfilesAsync(CancellationToken cancellationToken)
    {
        var wsl = ResolvePath("wsl.exe");
        if (wsl is null) return [];
        var profiles = new List<ShellProfile>
        {
            new() { Id = "wsl:default", DisplayName = "WSL — Default Distribution", ExecutablePath = wsl, Source = ShellProfileSource.Wsl, IsAutoDetected = true, SupportsElevation = false, SortOrder = 49 }
        };
        var result = await CaptureAsync(wsl, ["--list", "--quiet"], cancellationToken).ConfigureAwait(false);
        if (result.ExitCode == 0) profiles.AddRange(ParseWslDistributionList(result.Output).Select(CreateWslProfile));
        return profiles;
    }

    private async Task<IReadOnlyList<ShellProfile>> DiscoverVisualStudioProfilesAsync(CancellationToken cancellationToken)
    {
        var vswhere = FirstExisting(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe"),
            ResolvePath("vswhere.exe"));
        if (vswhere is null) return [];
        var result = await CaptureAsync(vswhere, ["-all", "-prerelease", "-products", "*", "-format", "json", "-utf8"], cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.Output)) return [];
        try
        {
            using var document = JsonDocument.Parse(result.Output);
            var profiles = new List<ShellProfile>();
            foreach (var instance in document.RootElement.EnumerateArray())
            {
                if (!instance.TryGetProperty("installationPath", out var pathElement)) continue;
                var root = pathElement.GetString();
                if (string.IsNullOrWhiteSpace(root)) continue;
                var id = instance.TryGetProperty("instanceId", out var idElement) ? idElement.GetString() ?? Slug(root) : Slug(root);
                var product = instance.TryGetProperty("displayName", out var displayElement) ? displayElement.GetString() ?? "Visual Studio" : "Visual Studio";
                var tools = Path.Combine(root, "Common7", "Tools");
                var devCmd = Path.Combine(tools, "VsDevCmd.bat");
                if (File.Exists(devCmd))
                {
                    var cmd = Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");
                    profiles.Add(new() { Id = $"developer:{id}:cmd", DisplayName = $"Developer Command Prompt — {product}", ExecutablePath = cmd, Arguments = ["/k", $"\"{devCmd}\" -arch=amd64 -host_arch=amd64"], Source = ShellProfileSource.Developer, IsAutoDetected = true, SupportsElevation = true, SortOrder = 70, DeveloperInstanceId = id });
                }
                var devPs = Path.Combine(tools, "Launch-VsDevShell.ps1");
                var ps = ResolvePath("pwsh.exe") ?? CreateWindowsPowerShellProfile().ExecutablePath;
                if (File.Exists(devPs) && (File.Exists(ps) || ResolvePath(ps) is not null))
                    profiles.Add(new() { Id = $"developer:{id}:pwsh", DisplayName = $"Developer PowerShell — {product}", ExecutablePath = ps, Arguments = ["-NoExit", "-ExecutionPolicy", "Bypass", "-File", devPs, "-Arch", "amd64", "-HostArch", "amd64", "-SkipAutomaticLocation"], Source = ShellProfileSource.Developer, IsAutoDetected = true, SupportsElevation = true, SortOrder = 60, DeveloperInstanceId = id });
            }
            return profiles;
        }
        catch (JsonException) { return []; }
    }

    private static async Task<(int ExitCode, string Output)> CaptureAsync(string executable, IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        try
        {
            var psi = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (var arg in args) psi.ArgumentList.Add(arg);
            using var process = Process.Start(psi);
            if (process is null) return (-1, string.Empty);
            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return (process.ExitCode, await stdout.ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException) { return (-1, string.Empty); }
    }

    private static string? ResolvePath(string command)
    {
        if (Path.IsPathFullyQualified(command)) return File.Exists(command) ? command : null;
        foreach (var raw in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try { var candidate = Path.Combine(raw.Trim('"'), command); if (File.Exists(candidate)) return candidate; } catch { }
        }
        return null;
    }

    private static string? FirstExisting(params string?[] candidates) => candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && File.Exists(c));
    private static string Slug(string value) => string.Concat(value.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
}
