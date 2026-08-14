using WinKero.Core.Models;

namespace WinKero.Terminal.Native.ProcessHosting;

public sealed record PreparedShellLaunch(string ExecutablePath, IReadOnlyList<string> Arguments, string? WorkingDirectory, string? DescriptorPath = null);

public static class ShellLaunchPreparation
{
    public static PreparedShellLaunch Prepare(ShellProfile profile, string? inheritedWorkingDirectory, string processHostPath, string descriptorDirectory)
    {
        var working = profile.StartingDirectoryPolicy switch
        {
            StartingDirectoryPolicy.Custom when !string.IsNullOrWhiteSpace(profile.CustomStartingDirectory) => Environment.ExpandEnvironmentVariables(profile.CustomStartingDirectory),
            StartingDirectoryPolicy.ProfileDefault => null,
            _ => inheritedWorkingDirectory
        };
        if (profile.EnvironmentOverrides.Count == 0)
            return new(profile.ExecutablePath, profile.Arguments, working);
        if (!File.Exists(processHostPath)) throw new FileNotFoundException("WinKero process host is required for shell environment overrides.", processHostPath);
        var descriptor = ShellLaunchDescriptor.From(profile, working);
        var path = ShellLaunchDescriptorStore.Create(descriptorDirectory, descriptor);
        return new(processHostPath, ["--descriptor", path, "--token", descriptor.Token], working, path);
    }
}
