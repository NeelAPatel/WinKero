using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinKero.Core.Models;

namespace WinKero.App.DesignSystem;

internal enum WinKeroTextRole
{
    Caption,
    Body,
    BodyStrong,
    BodyLarge,
    Subtitle,
    Title
}

/// <summary>
/// Shared product-owned layout metrics and bridges to Microsoft WinUI styles for UI built in C#.
/// Native control internals stay owned by WinUI; this class only standardizes WinKero composition.
/// </summary>
internal static class WinKeroUi
{
    public const double SpaceXs = 4;
    public const double SpaceS = 8;
    public const double SpaceM = 12;
    public const double SpaceL = 16;
    public const double SpaceXl = 24;
    public const double PageGutter = 36;
    public const double SectionWithTitle = 48;

    public const double GitCommitMessageMinHeight = 64;
    public const double DialogFieldMinWidth = 320;
    public const double BranchFlyoutWidth = 360;
    public const double BranchFlyoutMaxHeight = 480;
    public const double BranchListMaxHeight = 360;
    public const double PaneMinimumWidth = 80;
    public const double PaneMinimumHeight = 60;
    public const double PaneSplitterThickness = 4;
    public const double LegacyPaneSplitterThickness = 5;

    public static double EffectivePaneSplitterThickness(AppSettings settings)
        => IsLegacy(settings) ? LegacyPaneSplitterThickness : PaneSplitterThickness;

    public static bool IsLegacy(AppSettings settings) => settings.UiDensity == UiDensityMode.Legacy;

    public static Style Style(string key)
        => Application.Current.Resources[key] as Style
           ?? throw new InvalidOperationException($"Required WinUI style resource '{key}' was not found.");

    public static void ApplyTextRole(
        TextBlock text,
        AppSettings settings,
        WinKeroTextRole role,
        double legacyFontSize,
        bool legacySemiBold = false)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (IsLegacy(settings))
        {
            text.FontSize = legacyFontSize;
            if (legacySemiBold) text.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            return;
        }

        text.Style = Style(role switch
        {
            WinKeroTextRole.Caption => "CaptionTextBlockStyle",
            WinKeroTextRole.BodyStrong => "BodyStrongTextBlockStyle",
            WinKeroTextRole.BodyLarge => "BodyLargeTextBlockStyle",
            WinKeroTextRole.Subtitle => "SubtitleTextBlockStyle",
            WinKeroTextRole.Title => "TitleTextBlockStyle",
            _ => "BodyTextBlockStyle"
        });
    }

    public static Button IconButton(
        Symbol symbol,
        string toolTip,
        AppSettings settings,
        double legacyMinWidth = 28,
        double legacyMinHeight = 28,
        Thickness? legacyPadding = null)
    {
        var button = new Button { Content = new SymbolIcon(symbol) };
        ConfigureIconButton(button, toolTip, settings, legacyMinWidth, legacyMinHeight, legacyPadding);
        return button;
    }

    public static void ConfigureIconButton(
        Button button,
        string toolTip,
        AppSettings settings,
        double legacyMinWidth = 28,
        double legacyMinHeight = 28,
        Thickness? legacyPadding = null)
    {
        ArgumentNullException.ThrowIfNull(button);

        if (IsLegacy(settings))
        {
            button.MinWidth = legacyMinWidth;
            button.MinHeight = legacyMinHeight;
            if (legacyPadding is { } padding) button.Padding = padding;
        }
        else
        {
            // Full native WinUI sizing: SubtleButtonStyle supplies the standard
            // padding, typography, focus visuals, corner radius, and interaction states.
            button.Style = Style("SubtleButtonStyle");
        }

        ToolTipService.SetToolTip(button, toolTip);
    }

    public static void ConfigureDropDownButton(
        DropDownButton button,
        AppSettings settings,
        double legacyMinWidth,
        double legacyMinHeight,
        Thickness legacyPadding)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (!IsLegacy(settings)) return;

        button.MinWidth = legacyMinWidth;
        button.MinHeight = legacyMinHeight;
        button.Padding = legacyPadding;
    }

    public static void ConfigureRowButton(Button button, AppSettings settings, Thickness legacyPadding)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (IsLegacy(settings))
        {
            button.Padding = legacyPadding;
            return;
        }

        button.Style = Style("SubtleButtonStyle");
    }
}
