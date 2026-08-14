using WinKero.Core.Terminal;

namespace WinKero.Core.Tests;

internal static class TerminalHistoryTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("Terminal history strips active VT and OSC control sequences", () =>
        {
            var text = TerminalHistorySanitizer.ToPlainText("hello\x1b[31m red\x1b[0m\x1b]52;c;SECRET\x07 world\r\nnext\x08!");
            AssertEx.True(text.Contains("hello red world", StringComparison.Ordinal));
            AssertEx.False(text.Contains("SECRET", StringComparison.Ordinal));
            AssertEx.False(text.Contains('\x1b'));
            return Task.CompletedTask;
        });

        yield return new("Terminal history buffer retains only configured tail lines", () =>
        {
            var buffer = new BoundedTerminalHistoryBuffer(3);
            buffer.Append("one\ntwo\n");
            buffer.Append("three\nfour\n");
            AssertEx.Equal("two\nthree\nfour", buffer.GetText());
            return Task.CompletedTask;
        });

        yield return new("Terminal history search returns bounded matching lines", () =>
        {
            var results = TerminalHistorySearch.FindLines("alpha\nbeta error\ngamma\nsecond ERROR\nomega", "error", 1);
            AssertEx.Equal(1, results.Count);
            AssertEx.Equal(4, results[0].LineNumber);
            AssertEx.Equal("second ERROR", results[0].Text);
            return Task.CompletedTask;
        });

        yield return new("Terminal history buffer carries partial lines across chunks", () =>
        {
            var buffer = new BoundedTerminalHistoryBuffer(4);
            buffer.Append("hel");
            buffer.Append("lo\nworld");
            AssertEx.Equal("hello\nworld", buffer.GetText());
            return Task.CompletedTask;
        });
    }
}
