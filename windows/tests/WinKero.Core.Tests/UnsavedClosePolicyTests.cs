using WinKero.Core.Editor;

namespace WinKero.Core.Tests;

internal static class UnsavedClosePolicyTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return TestCase.Sync("unsaved close: discard always permits close", () =>
        {
            AssertEx.True(UnsavedClosePolicy.CanProceed(UnsavedCloseDecision.Discard, saveSucceeded: false));
        });

        yield return TestCase.Sync("unsaved close: cancel never permits close", () =>
        {
            AssertEx.False(UnsavedClosePolicy.CanProceed(UnsavedCloseDecision.Cancel, saveSucceeded: true));
        });

        yield return TestCase.Sync("unsaved close: save requires successful save", () =>
        {
            AssertEx.True(UnsavedClosePolicy.CanProceed(UnsavedCloseDecision.Save, saveSucceeded: true));
            AssertEx.False(UnsavedClosePolicy.CanProceed(UnsavedCloseDecision.Save, saveSucceeded: false));
        });
    }
}
