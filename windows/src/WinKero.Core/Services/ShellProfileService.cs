using WinKero.Core.Models;

namespace WinKero.Core.Services;

public static class ShellProfileService
{
    public const string WindowsPowerShell51Id = "builtin:powershell-5";
    public const string PowerShell7Id = "builtin:powershell-7";
    public const string CommandPromptId = "builtin:cmd";
    public const string GitBashId = "detected:git-bash";
    public const string WslDefaultId = "wsl:default";

    public static bool ValidateCustomProfile(ShellProfile profile, out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Source != ShellProfileSource.Custom)
        {
            error = "Profile is not a custom profile.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(profile.Id) || !profile.Id.StartsWith("custom:", StringComparison.OrdinalIgnoreCase))
        {
            error = "Custom profile ID must use the custom: prefix.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(profile.DisplayName))
        {
            error = "Display name is required.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(profile.ExecutablePath))
        {
            error = "Executable path is required.";
            return false;
        }
        if (profile.StartingDirectoryPolicy == StartingDirectoryPolicy.Custom && string.IsNullOrWhiteSpace(profile.CustomStartingDirectory))
        {
            error = "A custom starting directory is required when the custom policy is selected.";
            return false;
        }
        if (profile.EnvironmentOverrides.Keys.Any(string.IsNullOrWhiteSpace))
        {
            error = "Environment variable names cannot be empty.";
            return false;
        }
        error = null;
        return true;
    }

    public static EffectiveShellProfiles ResolveEffectiveProfiles(IEnumerable<ShellProfile> detectedProfiles, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(detectedProfiles);
        ArgumentNullException.ThrowIfNull(settings);

        var preferences = settings.ShellProfilePreferences.ToDictionary(p => p.ProfileId, StringComparer.OrdinalIgnoreCase);
        var all = new Dictionary<string, ShellProfile>(StringComparer.OrdinalIgnoreCase);

        foreach (var profile in detectedProfiles)
            all[profile.Id] = ApplyPreference(profile, preferences);

        foreach (var custom in settings.CustomShellProfiles.Where(p => ValidateCustomProfile(p, out _)))
            all[custom.Id] = ApplyPreference(custom, preferences);

        var ordered = all.Values
            .OrderBy(p => CategoryOrder(p.Source))
            .ThenBy(p => p.SortOrder)
            .ThenBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (ordered.Count == 0)
        {
            ordered.Add(new ShellProfile
            {
                Id = WindowsPowerShell51Id,
                DisplayName = "Windows PowerShell 5.1",
                ExecutablePath = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe",
                Source = ShellProfileSource.BuiltIn,
                IsAutoDetected = true,
                IsAvailable = true,
                SupportsElevation = true,
                SortOrder = 20
            });
        }

        var requested = ordered.FirstOrDefault(p => p.IsAvailable && string.Equals(p.Id, settings.DefaultShellProfileId, StringComparison.OrdinalIgnoreCase));
        var fallback = requested
            ?? ordered.FirstOrDefault(p => p.IsAvailable && string.Equals(p.Id, WindowsPowerShell51Id, StringComparison.OrdinalIgnoreCase))
            ?? ordered.FirstOrDefault(p => p.IsAvailable && string.Equals(p.Id, CommandPromptId, StringComparison.OrdinalIgnoreCase))
            ?? ordered.FirstOrDefault(p => p.IsAvailable)
            ?? ordered[0];

        var visible = ordered.Where(p => p.ShowInProfileMenu && p.IsAvailable).ToList();
        if (fallback.IsAvailable && !visible.Any(p => string.Equals(p.Id, fallback.Id, StringComparison.OrdinalIgnoreCase)))
            visible.Insert(0, fallback);

        return new EffectiveShellProfiles(ordered, visible, fallback);
    }

    private static ShellProfile ApplyPreference(ShellProfile profile, IReadOnlyDictionary<string, ShellProfilePreference> preferences)
        => preferences.TryGetValue(profile.Id, out var pref)
            ? profile with { ShowInProfileMenu = pref.ShowInProfileMenu, SortOrder = pref.SortOrder }
            : profile;

    private static int CategoryOrder(ShellProfileSource source) => source switch
    {
        ShellProfileSource.BuiltIn => 0,
        ShellProfileSource.Detected => 1,
        ShellProfileSource.Wsl => 2,
        ShellProfileSource.Developer => 3,
        ShellProfileSource.Custom => 4,
        _ => 9
    };
}
