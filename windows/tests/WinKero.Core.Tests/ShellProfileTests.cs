using WinKero.Core.Models;
using WinKero.Core.Services;

namespace WinKero.Core.Tests;

internal static class ShellProfileTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("profiles.custom-validation-rejects-empty-name-or-executable", CustomValidation);
        yield return new("profiles.merge-applies-visibility-order-and-default", MergePreferences);
        yield return new("profiles.unavailable-default-falls-back-to-powershell5", MissingDefaultFallback);
        yield return new("profiles.elevation-is-launch-mode-not-duplicate-profile", ElevationNotDuplicated);
    }

    private static Task CustomValidation()
    {
        var invalid = new ShellProfile { Id = "custom:x", DisplayName = " ", ExecutablePath = "" , Source = ShellProfileSource.Custom };
        AssertEx.False(ShellProfileService.ValidateCustomProfile(invalid, out _));
        var valid = invalid with { DisplayName = "MSYS2", ExecutablePath = @"C:\msys64\usr\bin\bash.exe" };
        AssertEx.True(ShellProfileService.ValidateCustomProfile(valid, out _));
        return Task.CompletedTask;
    }

    private static Task MergePreferences()
    {
        var detected = new[]
        {
            Profile("builtin:pwsh", "PowerShell 7", ShellProfileSource.Detected, true),
            Profile("builtin:cmd", "Command Prompt", ShellProfileSource.BuiltIn, true)
        };
        var settings = AppSettings.CreateDefault() with
        {
            DefaultShellProfileId = "builtin:cmd",
            ShellProfilePreferences =
            [
                new ShellProfilePreference("builtin:cmd", true, 0),
                new ShellProfilePreference("builtin:pwsh", false, 5)
            ]
        };
        var result = ShellProfileService.ResolveEffectiveProfiles(detected, settings);
        AssertEx.Equal("builtin:cmd", result.DefaultProfile.Id);
        AssertEx.Equal(1, result.VisibleProfiles.Count);
        AssertEx.Equal("builtin:cmd", result.VisibleProfiles[0].Id);
        return Task.CompletedTask;
    }

    private static Task MissingDefaultFallback()
    {
        var profiles = new[]
        {
            Profile(ShellProfileService.WindowsPowerShell51Id, "Windows PowerShell", ShellProfileSource.BuiltIn, true),
            Profile("builtin:missing", "Missing", ShellProfileSource.Detected, false)
        };
        var settings = AppSettings.CreateDefault() with { DefaultShellProfileId = "builtin:missing" };
        var result = ShellProfileService.ResolveEffectiveProfiles(profiles, settings);
        AssertEx.Equal(ShellProfileService.WindowsPowerShell51Id, result.DefaultProfile.Id);
        return Task.CompletedTask;
    }

    private static Task ElevationNotDuplicated()
    {
        var p = Profile("builtin:pwsh", "PowerShell 7", ShellProfileSource.Detected, true) with { SupportsElevation = true };
        var result = ShellProfileService.ResolveEffectiveProfiles([p], AppSettings.CreateDefault() with { DefaultShellProfileId = p.Id });
        AssertEx.Equal(1, result.AllProfiles.Count);
        AssertEx.True(result.AllProfiles[0].SupportsElevation);
        return Task.CompletedTask;
    }

    private static ShellProfile Profile(string id, string name, ShellProfileSource source, bool available) => new()
    {
        Id = id,
        DisplayName = name,
        ExecutablePath = name + ".exe",
        Source = source,
        IsAutoDetected = source != ShellProfileSource.Custom,
        IsAvailable = available,
        ShowInProfileMenu = true
    };
}
