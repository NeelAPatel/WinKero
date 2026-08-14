using System.Diagnostics;
using WinKero.Terminal.Native.ProcessHosting;

namespace WinKero.ProcessHost;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var descriptorPath = Get(args, "--descriptor");
            var token = Get(args, "--token");
            var launch = ShellLaunchDescriptorStore.ReadAndDelete(descriptorPath, token);
            var psi = new ProcessStartInfo(launch.ExecutablePath)
            {
                UseShellExecute = false,
                WorkingDirectory = string.IsNullOrWhiteSpace(launch.WorkingDirectory) ? Environment.CurrentDirectory : launch.WorkingDirectory
            };
            foreach (var arg in launch.Arguments) psi.ArgumentList.Add(arg);
            foreach (var (key, value) in launch.EnvironmentOverrides)
            {
                if (value is null) psi.Environment.Remove(key);
                else psi.Environment[key] = Environment.ExpandEnvironmentVariables(value);
            }
            using var child = Process.Start(psi) ?? throw new InvalidOperationException("Shell process did not start.");
            await child.WaitForExitAsync();
            return child.ExitCode;
        }
        catch (Exception ex) { Console.Error.WriteLine($"WinKero ProcessHost: {ex.Message}"); return 1; }
    }

    private static string Get(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1])) throw new ArgumentException($"Missing {name}.");
        return args[index + 1];
    }
}
