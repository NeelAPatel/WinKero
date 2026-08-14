using WinKero.Terminal.Native.ProcessHosting;

namespace WinKero.IntegrationTests;

internal static class ProcessHostTests
{
    public static void Register()
    {
        TestHarness.Add("Process host descriptor validates environment names", () =>
        {
            var invalid = new ShellLaunchDescriptor("x.exe", [], null, new Dictionary<string, string?> { ["A=B"] = "x" }, "token");
            AssertEx.False(invalid.IsValid(out _));
            var valid = invalid with { EnvironmentOverrides = new Dictionary<string, string?> { ["A"] = "B" }, Token = new string('A', 64) };
            AssertEx.True(valid.IsValid(out _));
        });
    }
}
