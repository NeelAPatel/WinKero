using WinKero.Terminal.Native;

namespace WinKero.IntegrationTests;

internal static class ConPtyIntegrationTests
{
    public static void Register()
    {
        TestHarness.Add("conpty.cmd-input-output-resize-clean-exit", CmdRoundTripAsync);
        TestHarness.Add("conpty.powershell51-unicode-roundtrip", WindowsPowerShellUnicodeAsync);
        TestHarness.Add("conpty.repeated-create-destroy", RepeatedCreateDestroyAsync);
    }

    private static async Task CmdRoundTripAsync()
    {
        await using var probe = await ConPtyProbe.StartAsync("cmd.exe", ["/Q", "/K"], Environment.CurrentDirectory, 100, 32);
        probe.Write("echo WINKERO_CONPTY_OK\r");
        var output = await probe.WaitForOutputAsync(x => x.Contains("WINKERO_CONPTY_OK", StringComparison.Ordinal), TimeSpan.FromSeconds(8));
        AssertEx.Contains("WINKERO_CONPTY_OK", output);
        probe.Resize(140, 45);
        probe.Write("exit\r");
        await probe.WaitForExitAsync(TimeSpan.FromSeconds(8));
    }

    private static async Task WindowsPowerShellUnicodeAsync()
    {
        var ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
        await using var probe = await ConPtyProbe.StartAsync(ps, ["-NoLogo", "-NoProfile"], Environment.CurrentDirectory, 100, 32);
        probe.Write("[Console]::OutputEncoding=[Text.UTF8Encoding]::new(); Write-Output 'WinKero_✓_日本語'\r");
        var output = await probe.WaitForOutputAsync(x => x.Contains("WinKero_✓_日本語", StringComparison.Ordinal), TimeSpan.FromSeconds(10));
        AssertEx.Contains("WinKero_✓_日本語", output);
        probe.Write("exit\r");
        await probe.WaitForExitAsync(TimeSpan.FromSeconds(8));
    }

    private static async Task RepeatedCreateDestroyAsync()
    {
        for (var i = 0; i < 8; i++)
        {
            await using var probe = await ConPtyProbe.StartAsync("cmd.exe", ["/Q", "/K"], Environment.CurrentDirectory, 80, 24);
            probe.Write($"echo LOOP_{i}\r");
            await probe.WaitForOutputAsync(x => x.Contains($"LOOP_{i}", StringComparison.Ordinal), TimeSpan.FromSeconds(6));
            probe.Write("exit\r");
            await probe.WaitForExitAsync(TimeSpan.FromSeconds(6));
        }
    }
}
