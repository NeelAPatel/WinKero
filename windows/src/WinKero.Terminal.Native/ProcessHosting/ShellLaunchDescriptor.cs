using System.Security.Cryptography;
using WinKero.Core.Models;

namespace WinKero.Terminal.Native.ProcessHosting;

public sealed record ShellLaunchDescriptor(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory,
    IReadOnlyDictionary<string, string?> EnvironmentOverrides,
    string Token)
{
    public bool IsValid(out string? error)
    {
        if (string.IsNullOrWhiteSpace(ExecutablePath)) { error = "Executable path is required."; return false; }
        if (string.IsNullOrWhiteSpace(Token) || Token.Length < 32) { error = "Launch token is invalid."; return false; }
        if (EnvironmentOverrides.Keys.Any(k => string.IsNullOrWhiteSpace(k) || k.Contains('='))) { error = "Environment variable names cannot contain '=' or be empty."; return false; }
        error = null;
        return true;
    }

    public static ShellLaunchDescriptor From(ShellProfile profile, string? workingDirectory)
        => new(profile.ExecutablePath, profile.Arguments, workingDirectory, profile.EnvironmentOverrides, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
}
