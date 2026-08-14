using Microsoft.Terminal.Wpf;
using WinKero.Core.Models;

namespace WinKero.Terminal.Native;

public static class TerminalThemeCatalog
{
    public static TerminalTheme Create(string? id, CursorShape cursorShape, bool blinkCursor)
    {
        var key = string.IsNullOrWhiteSpace(id) ? "Campbell" : id.Trim();
        var palette = key.ToUpperInvariant() switch
        {
            "CAMPBELL LIGHT" => CampbellLight(),
            "ONE HALF DARK" => OneHalfDark(),
            "ONE HALF LIGHT" => OneHalfLight(),
            "TANGO DARK" => TangoDark(),
            "TANGO LIGHT" => TangoLight(),
            _ => Campbell()
        };
        return new TerminalTheme
        {
            DefaultBackground = ColorRef(palette.Background),
            DefaultForeground = ColorRef(palette.Foreground),
            DefaultSelectionBackground = ColorRef(palette.Selection),
            CursorStyle = Cursor(cursorShape, blinkCursor),
            ColorTable = palette.Table.Select(ColorRef).ToArray()
        };
    }

    private static CursorStyle Cursor(CursorShape shape, bool blink) => (shape, blink) switch
    {
        (CursorShape.Underline, true) => CursorStyle.BlinkingUnderline,
        (CursorShape.Underline, false) => CursorStyle.SteadyUnderline,
        (CursorShape.Bar, true) => CursorStyle.BlinkingBar,
        (CursorShape.Bar, false) => CursorStyle.SteadyBar,
        (CursorShape.Block, false) => CursorStyle.SteadyBlock,
        _ => CursorStyle.BlinkingBlock
    };

    private static uint ColorRef(string rgb)
    {
        var hex = rgb.TrimStart('#');
        if (hex.Length != 6) throw new FormatException($"Invalid RGB color '{rgb}'.");
        var r = Convert.ToByte(hex[..2], 16);
        var g = Convert.ToByte(hex.Substring(2, 2), 16);
        var b = Convert.ToByte(hex.Substring(4, 2), 16);
        return (uint)(r | (g << 8) | (b << 16));
    }

    private static Palette Campbell() => new("#0C0C0C", "#CCCCCC", "#FFFFFF", [
        "#0C0C0C", "#C50F1F", "#13A10E", "#C19C00", "#0037DA", "#881798", "#3A96DD", "#CCCCCC",
        "#767676", "#E74856", "#16C60C", "#F9F1A5", "#3B78FF", "#B4009E", "#61D6D6", "#F2F2F2"]);

    private static Palette CampbellLight() => Campbell() with { Background = "#FFFFFF", Foreground = "#0C0C0C", Selection = "#C8C8C8" };

    private static Palette OneHalfDark() => new("#282C34", "#DCDFE4", "#4F5666", [
        "#282C34", "#E06C75", "#98C379", "#E5C07B", "#61AFEF", "#C678DD", "#56B6C2", "#DCDFE4",
        "#5A6374", "#E06C75", "#98C379", "#E5C07B", "#61AFEF", "#C678DD", "#56B6C2", "#DCDFE4"]);

    private static Palette OneHalfLight() => new("#FAFAFA", "#383A42", "#E5E5E6", [
        "#383A42", "#E45649", "#50A14F", "#C18401", "#0184BC", "#A626A4", "#0997B3", "#FAFAFA",
        "#4F525D", "#DF6C75", "#98C379", "#E4C07A", "#61AFEF", "#C577DD", "#56B5C1", "#FFFFFF"]);

    private static Palette TangoDark() => new("#000000", "#D3D7CF", "#4D4D4D", [
        "#000000", "#CC0000", "#4E9A06", "#C4A000", "#3465A4", "#75507B", "#06989A", "#D3D7CF",
        "#555753", "#EF2929", "#8AE234", "#FCE94F", "#729FCF", "#AD7FA8", "#34E2E2", "#EEEEEC"]);

    private static Palette TangoLight() => TangoDark() with { Background = "#FFFFFF", Foreground = "#2E3436", Selection = "#D3D7CF" };

    private sealed record Palette(string Background, string Foreground, string Selection, string[] Table);
}
