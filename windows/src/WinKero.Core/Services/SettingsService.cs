using WinKero.Core.Models;

namespace WinKero.Core.Services;

public static class SettingsService
{
    public static AppSettings Validate(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var custom = settings.CustomShellProfiles
            .Where(p => ShellProfileService.ValidateCustomProfile(p, out _))
            .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .ToList();

        var prefs = settings.ShellProfilePreferences
            .Where(p => !string.IsNullOrWhiteSpace(p.ProfileId))
            .GroupBy(p => p.ProfileId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .ToList();

        return settings with
        {
            SchemaVersion = AppSettings.CurrentSchemaVersion,
            UiDensity = Enum.IsDefined(settings.UiDensity) ? settings.UiDensity : UiDensityMode.Default,
            FontFamily = string.IsNullOrWhiteSpace(settings.FontFamily) ? "Cascadia Mono" : settings.FontFamily.Trim(),
            FontSize = Math.Clamp(settings.FontSize, 8, 32),
            SidebarFontSize = Math.Clamp(settings.SidebarFontSize, 9, 18),
            DefaultShellProfileId = string.IsNullOrWhiteSpace(settings.DefaultShellProfileId)
                ? ShellProfileService.WindowsPowerShell51Id
                : settings.DefaultShellProfileId.Trim(),
            CustomShellProfiles = custom,
            ShellProfilePreferences = prefs,
            MaxHistoryLinesPerTerminal = Math.Clamp(settings.MaxHistoryLinesPerTerminal, 500, 100_000),
            MaxHistoryBytesGlobal = Math.Clamp(settings.MaxHistoryBytesGlobal, 8L * 1024 * 1024, 2L * 1024 * 1024 * 1024)
        };
    }

    public static AppSettings MigrateAndValidate(AppSettings settings)
    {
        if (settings.SchemaVersion > AppSettings.CurrentSchemaVersion)
            throw new InvalidDataException($"Settings schema {settings.SchemaVersion} is newer than supported schema {AppSettings.CurrentSchemaVersion}.");

        // v0 was the development shape immediately before v0.1 freeze.
        // v1 predates UI density. Missing UiDensity values deserialize to Legacy so the
        // stabilized v0.1.1 appearance remains the compatibility baseline.
        return Validate(settings with { SchemaVersion = AppSettings.CurrentSchemaVersion });
    }
}
