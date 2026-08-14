using System.Security.Cryptography;
using System.Text.Json;
using WinKero.Core.Models;

namespace WinKero.Terminal.Native.ProcessHosting;

public static class ShellLaunchDescriptorStore
{
    public static string Create(string directory, ShellLaunchDescriptor descriptor)
    {
        if (!descriptor.IsValid(out var error)) throw new ArgumentException(error, nameof(descriptor));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"launch-{Guid.NewGuid():N}.json");
        var options = OperatingSystem.IsWindows() ? FileOptions.WriteThrough : FileOptions.None;
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16 * 1024, options);
        JsonSerializer.Serialize(stream, descriptor, WinKeroJson.Options);
        stream.Flush(flushToDisk: true);
        return path;
    }

    public static ShellLaunchDescriptor ReadAndDelete(string path, string token)
    {
        ShellLaunchDescriptor descriptor;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            descriptor = JsonSerializer.Deserialize<ShellLaunchDescriptor>(stream, WinKeroJson.Options) ?? throw new InvalidDataException("Invalid shell launch descriptor.");
        try { File.Delete(path); } catch { }
        if (!descriptor.IsValid(out var error)) throw new InvalidDataException(error);
        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(descriptor.Token), System.Text.Encoding.UTF8.GetBytes(token)))
            throw new UnauthorizedAccessException("Shell launch descriptor token mismatch.");
        return descriptor;
    }
}
