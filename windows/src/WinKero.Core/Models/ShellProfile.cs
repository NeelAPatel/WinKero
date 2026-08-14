namespace WinKero.Core.Models;

public enum ShellProfileSource { BuiltIn, Detected, Wsl, Developer, Custom }
public enum StartingDirectoryPolicy { Inherit, ProfileDefault, Custom }
public enum ShellLaunchMode { Normal, Administrator }

public sealed record ShellProfile
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string ExecutablePath { get; init; }
    public List<string> Arguments { get; init; } = [];
    public StartingDirectoryPolicy StartingDirectoryPolicy { get; init; } = StartingDirectoryPolicy.Inherit;
    public string? CustomStartingDirectory { get; init; }
    public Dictionary<string, string?> EnvironmentOverrides { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string? IconSource { get; init; }
    public ShellProfileSource Source { get; init; }
    public bool IsAutoDetected { get; init; }
    public bool IsAvailable { get; init; } = true;
    public bool ShowInProfileMenu { get; init; } = true;
    public int SortOrder { get; init; } = 100;
    public bool SupportsElevation { get; init; }
    public string? WslDistributionName { get; init; }
    public string? DeveloperInstanceId { get; init; }
}

public sealed record ShellProfilePreference(string ProfileId, bool ShowInProfileMenu, int SortOrder);

public sealed record EffectiveShellProfiles(
    IReadOnlyList<ShellProfile> AllProfiles,
    IReadOnlyList<ShellProfile> VisibleProfiles,
    ShellProfile DefaultProfile);
