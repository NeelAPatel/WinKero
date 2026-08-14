using WinKero.Core.Models;
using WinKero.Terminal.Native;

namespace WinKero.IntegrationTests;

internal static class ShellDiscoveryTests
{
    public static void Register()
    {
        TestHarness.Add("WSL list parsing removes blank and NUL content", () =>
        {
            var names = WindowsShellDiscoveryService.ParseWslDistributionList("Ubuntu\0\r\nFedora\r\n\r\n");
            AssertEx.Equal(2, names.Count);
            AssertEx.Equal("Ubuntu", names[0]);
            AssertEx.Equal("Fedora", names[1]);
        });

        TestHarness.Add("Git Bash cwd translation uses MSYS drive syntax", () =>
        {
            var translated = ShellWorkingDirectoryTranslator.ToGitBash(@"D:\Code\Win Kero");
            AssertEx.Equal("/d/Code/Win Kero", translated);
        });

        TestHarness.Add("WSL profile is never marked as Windows administrator capable", () =>
        {
            var profile = WindowsShellDiscoveryService.CreateWslProfile("Ubuntu");
            AssertEx.Equal(ShellProfileSource.Wsl, profile.Source);
            AssertEx.False(profile.SupportsElevation);
            AssertEx.Equal("Ubuntu", profile.WslDistributionName!);
        });
    }
}
