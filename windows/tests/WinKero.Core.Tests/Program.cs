namespace WinKero.Core.Tests;

internal static class Program
{
    public static async Task<int> Main()
    {
        var cases = new List<TestCase>();
        cases.AddRange(PaneLayoutTests.Cases());
        cases.AddRange(SettingsPersistenceTests.Cases());
        cases.AddRange(ShellProfileTests.Cases());
        cases.AddRange(GitParsingTests.Cases());
        cases.AddRange(GitCommitPolicyTests.Cases());
        cases.AddRange(FileTreeServiceTests.Cases());
        cases.AddRange(DiffParsingTests.Cases());
        cases.AddRange(SearchTests.Cases());
        cases.AddRange(EditorTests.Cases());
        cases.AddRange(WorkspaceStateTests.Cases());
        cases.AddRange(TerminalHistoryTests.Cases());
        cases.AddRange(UnsavedClosePolicyTests.Cases());
        cases.AddRange(WindowClosePersistenceTests.Cases());

        var failed = 0;
        foreach (var test in cases)
        {
            try
            {
                await test.Body();
                Console.WriteLine($"PASS {test.Name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.Error.WriteLine($"FAIL {test.Name}: {ex.Message}");
            }
        }

        Console.WriteLine($"Core tests: {cases.Count - failed} passed, {failed} failed, {cases.Count} total.");
        return failed == 0 ? 0 : 1;
    }
}
