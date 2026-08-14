using System.Diagnostics;

namespace WinKero.Terminal.Native;

public static class ShellWorkingDirectoryTranslator
{
    public static string ToGitBash(string windowsPath)
    {
        if (string.IsNullOrWhiteSpace(windowsPath)) throw new ArgumentException("Path is required.", nameof(windowsPath));
        var full = Path.GetFullPath(windowsPath);
        if (full.Length >= 3 && char.IsLetter(full[0]) && full[1] == ':')
            return $"/{char.ToLowerInvariant(full[0])}{full[2..].Replace('\\', '/')}";
        return full.Replace('\\', '/');
    }

    public static async Task<string?> TryToWslAsync(string windowsPath, string? distribution, CancellationToken cancellationToken = default)
    {
        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(distribution)) { args.Add("-d"); args.Add(distribution); }
        args.Add("--"); args.Add("wslpath"); args.Add("-a"); args.Add("-u"); args.Add(windowsPath);
        var result = await RunCaptureAsync("wsl.exe", args, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.Output.Trim() : null;
    }

    private static async Task<(int ExitCode, string Output)> RunCaptureAsync(string executable, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in arguments) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi);
        if (process is null) return (-1, string.Empty);
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return (process.ExitCode, await stdout.ConfigureAwait(false));
    }
}
