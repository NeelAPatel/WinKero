using WinKero.Core.Models;

namespace WinKero.Terminal.Native;

public sealed record TerminalLaunchRequest(
    ShellProfile Profile,
    ShellLaunchMode LaunchMode,
    string? WorkingDirectory,
    CursorShape CursorShape,
    bool BlinkCursor,
    bool RestoreHistory = false,
    string? HistoryFilePath = null,
    int MaxHistoryLines = 10_000,
    string ThemeId = "Campbell",
    string FontFamily = "Cascadia Mono",
    double FontSize = 13,
    bool LogOutput = false,
    string? ProcessHostPath = null,
    string? LaunchDescriptorDirectory = null);
