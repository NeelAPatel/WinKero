using WinKero.Core.Models;
using WinKero.Core.Services;

namespace WinKero.Core.Tests;

internal static class SettingsPersistenceTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("settings.defaults-match-canonical-ranges", Defaults);
        yield return new("settings.validation-clamps-invalid-numeric-values", Validation);
        yield return new("settings.validation-rejects-unknown-ui-density", DensityValidation);
        yield return new("settings.schema-v1-migrates-to-legacy-ui-density", DensityMigration);
        yield return new("persistence.atomic-save-load-roundtrip", RoundTrip);
        yield return new("persistence.corrupt-primary-falls-back-to-backup", BackupFallback);
        yield return new("persistence.corrupt-both-returns-safe-default", BothCorrupt);
        yield return new("persistence.state-schema-zero-migrates-to-current", StateMigration);
        yield return new("mru.activate-moves-existing-item-to-front-without-duplicate", MruOrdering);
    }

    private static Task Defaults()
    {
        var settings = AppSettings.CreateDefault();
        AssertEx.Equal(AppearanceMode.System, settings.Appearance);
        AssertEx.Equal(ToolbarVisibilityMode.Auto, settings.ToolbarVisibility);
        AssertEx.Equal(UiDensityMode.Default, settings.UiDensity);
        AssertEx.Equal(13d, settings.FontSize);
        AssertEx.Equal(14d, settings.SidebarFontSize);
        AssertEx.Equal(CursorShape.Block, settings.CursorShape);
        AssertEx.True(settings.BlinkCursor);
        AssertEx.False(settings.RestoreSessionHistory);
        return Task.CompletedTask;
    }

    private static Task DensityValidation()
    {
        var settings = AppSettings.CreateDefault() with { UiDensity = (UiDensityMode)999 };
        var validated = SettingsService.Validate(settings);
        AssertEx.Equal(UiDensityMode.Default, validated.UiDensity);
        return Task.CompletedTask;
    }

    private static Task DensityMigration()
    {
        var json = """{"schemaVersion":1,"appearance":"system"}""";
        var legacy = WinKeroJson.Deserialize<AppSettings>(json) ?? throw new InvalidOperationException("Could not deserialize v1 settings.");
        var migrated = SettingsService.MigrateAndValidate(legacy);
        AssertEx.Equal(AppSettings.CurrentSchemaVersion, migrated.SchemaVersion);
        AssertEx.Equal(UiDensityMode.Legacy, migrated.UiDensity);
        return Task.CompletedTask;
    }

    private static Task Validation()
    {
        var settings = AppSettings.CreateDefault() with { FontSize = 100, SidebarFontSize = 2 };
        var validated = SettingsService.Validate(settings);
        AssertEx.Equal(32d, validated.FontSize);
        AssertEx.Equal(9d, validated.SidebarFontSize);
        return Task.CompletedTask;
    }

    private static async Task RoundTrip()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var store = new AtomicJsonStore<AppSettings>(path, AppSettings.CreateDefault, SettingsService.MigrateAndValidate);
        var expected = AppSettings.CreateDefault() with { Appearance = AppearanceMode.Dark, UiDensity = UiDensityMode.Compact, FontSize = 15 };
        await store.SaveAsync(expected);
        var actual = await store.LoadAsync();
        AssertEx.Equal(AppearanceMode.Dark, actual.Appearance);
        AssertEx.Equal(UiDensityMode.Compact, actual.UiDensity);
        AssertEx.Equal(15d, actual.FontSize);
        AssertEx.True(File.Exists(path));
    }

    private static async Task BackupFallback()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var backup = path + ".bak";
        var store = new AtomicJsonStore<AppSettings>(path, AppSettings.CreateDefault, SettingsService.MigrateAndValidate);
        await store.SaveAsync(AppSettings.CreateDefault() with { FontSize = 16 });
        File.Copy(path, backup, true);
        await File.WriteAllTextAsync(path, "{ broken json");
        var restored = await store.LoadAsync();
        AssertEx.Equal(16d, restored.FontSize);
    }

    private static async Task BothCorrupt()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        await File.WriteAllTextAsync(path, "bad");
        await File.WriteAllTextAsync(path + ".bak", "also bad");
        var store = new AtomicJsonStore<AppSettings>(path, AppSettings.CreateDefault, SettingsService.MigrateAndValidate);
        var restored = await store.LoadAsync();
        AssertEx.Equal(13d, restored.FontSize);
    }

    private static Task StateMigration()
    {
        var old = new AppState { SchemaVersion = 0 };
        var migrated = StatePersistenceService.MigrateAndValidate(old);
        AssertEx.Equal(AppState.CurrentSchemaVersion, migrated.SchemaVersion);
        return Task.CompletedTask;
    }

    private static Task MruOrdering()
    {
        var mru = new MruService<string>(StringComparer.OrdinalIgnoreCase);
        mru.Activate("a"); mru.Activate("b"); mru.Activate("a");
        AssertEx.Equal(2, mru.Items.Count);
        AssertEx.Equal("a", mru.Items[0]);
        AssertEx.Equal("b", mru.Items[1]);
        return Task.CompletedTask;
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "winkero-tests", Guid.NewGuid().ToString("N"));
        public TempDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
    }
}
