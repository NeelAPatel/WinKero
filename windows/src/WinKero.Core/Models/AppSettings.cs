namespace WinKero.Core.Models;

public enum AppearanceMode { System, Light, Dark }
public enum UiDensityMode { Legacy, Default, Compact }
public enum ToolbarVisibilityMode { Hide, Auto, AlwaysShow }
public enum CursorShape { Block, Bar, Underline }
public enum FontWeightChoice { Light, Regular, Medium, SemiBold, Bold }

public sealed record ThemeSettings
{
    public string DarkThemeId { get; init; } = "Campbell";
    public string LightThemeId { get; init; } = "Campbell Light";
}

public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 2;
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public AppearanceMode Appearance { get; init; } = AppearanceMode.System;
    public UiDensityMode UiDensity { get; init; } = UiDensityMode.Legacy;
    public ToolbarVisibilityMode ToolbarVisibility { get; init; } = ToolbarVisibilityMode.Auto;
    public ThemeSettings Themes { get; init; } = new();
    public string FontFamily { get; init; } = "JetBrains Mono";
    public double FontSize { get; init; } = 13;
    public FontWeightChoice FontWeight { get; init; } = FontWeightChoice.Regular;
    public double SidebarFontSize { get; init; } = 14;
    public string DefaultShellProfileId { get; init; } = "builtin:powershell-7";
    public List<ShellProfile> CustomShellProfiles { get; init; } = [];
    public List<ShellProfilePreference> ShellProfilePreferences { get; init; } = [];
    public CursorShape CursorShape { get; init; } = CursorShape.Block;
    public bool BlinkCursor { get; init; } = true;
    public bool RestoreSessionHistory { get; init; }
    public bool WrapEditorLines { get; init; } = true;
    public int MaxHistoryLinesPerTerminal { get; init; } = 10_000;
    public long MaxHistoryBytesGlobal { get; init; } = 128L * 1024 * 1024;

    public static AppSettings CreateDefault() => new() { UiDensity = UiDensityMode.Default };
}
