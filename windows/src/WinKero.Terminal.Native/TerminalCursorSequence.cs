using WinKero.Core.Models;

namespace WinKero.Terminal.Native;

public static class TerminalCursorSequence
{
    public static string Build(CursorShape shape, bool blink)
    {
        var value = shape switch
        {
            CursorShape.Block => blink ? 1 : 2,
            CursorShape.Underline => blink ? 3 : 4,
            CursorShape.Bar => blink ? 5 : 6,
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };
        return $"\u001b[{value} q";
    }
}
