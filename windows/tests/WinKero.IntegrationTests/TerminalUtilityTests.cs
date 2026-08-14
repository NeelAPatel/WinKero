using WinKero.Core.Models;
using WinKero.Terminal.Native;

namespace WinKero.IntegrationTests;

internal static class TerminalUtilityTests
{
    public static void Register()
    {
        TestHarness.Add("Windows command line preserves simple arguments", () =>
        {
            var result = WindowsCommandLine.Build(@"C:\Program Files\PowerShell\7\pwsh.exe", ["-NoLogo", "-NoExit"]);
            AssertEx.Equal("\"C:\\Program Files\\PowerShell\\7\\pwsh.exe\" -NoLogo -NoExit", result);
        });

        TestHarness.Add("Windows command line escapes quotes and trailing slashes", () =>
        {
            var result = WindowsCommandLine.Build(@"C:\shell.exe", ["a b", "x\\\"y", @"C:\ends with slash\\"]);
            var expected = "C:\\shell.exe \"a b\" \"x\\\\\\\"y\" \"C:\\ends with slash" + new string('\\', 4) + "\"";
            AssertEx.Equal(expected, result);
        });

        TestHarness.Add("Cursor sequences match DECSCUSR", () =>
        {
            AssertEx.Equal("\u001b[1 q", TerminalCursorSequence.Build(CursorShape.Block, blink: true));
            AssertEx.Equal("\u001b[6 q", TerminalCursorSequence.Build(CursorShape.Bar, blink: false));
            AssertEx.Equal("\u001b[3 q", TerminalCursorSequence.Build(CursorShape.Underline, blink: true));
        });

        TestHarness.Add("OSC parser extracts title split across chunks", () =>
        {
            var parser = new TerminalMetadataParser();
            parser.Push("hello\u001b]2;Power");
            parser.Push("Shell 7\a world");
            AssertEx.Equal("PowerShell 7", parser.LastTitle!);
        });

        TestHarness.Add("OSC parser extracts Windows file URI cwd", () =>
        {
            var parser = new TerminalMetadataParser();
            parser.Push("\u001b]7;file://localhost/C:/Code/WinKero\u001b\\");
            AssertEx.Equal(@"C:\Code\WinKero", parser.LastCurrentDirectory!);
        });

        TestHarness.Add("OSC parser ignores malformed metadata without dropping later records", () =>
        {
            var parser = new TerminalMetadataParser();
            parser.Push("\u001b]bogus\a\u001b]0;Good title\a");
            AssertEx.Equal("Good title", parser.LastTitle!);
        });
    }
}
