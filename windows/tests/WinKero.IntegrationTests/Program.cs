namespace WinKero.IntegrationTests;

internal static class Program
{
    public static Task<int> Main()
    {
        TerminalUtilityTests.Register();
        ShellDiscoveryTests.Register();
        ElevationProtocolTests.Register();
        ProcessHostTests.Register();
        GitIntegrationTests.Register();
        FileEditorIntegrationTests.Register();
        ConPtyIntegrationTests.Register();
        return TestHarness.RunAsync();
    }
}
