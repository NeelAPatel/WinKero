using WinKero.Core.Models;

namespace WinKero.Core.Projects;

public sealed record ProjectDirectoryResolution(string Directory, bool IsPinned, bool IsGitRoot);

public static class ProjectDirectoryResolver
{
    public static ProjectDirectoryResolution Resolve(string? currentDirectory, ProjectDirectoryMode mode, string? pinnedDirectory)
    {
        if (mode == ProjectDirectoryMode.Pinned)
        {
            if (string.IsNullOrWhiteSpace(pinnedDirectory)) throw new ArgumentException("Pinned project directory is empty.", nameof(pinnedDirectory));
            var pinned = Path.GetFullPath(Environment.ExpandEnvironmentVariables(pinnedDirectory));
            return new ProjectDirectoryResolution(pinned, true, HasGitMarker(pinned));
        }

        var cwd = string.IsNullOrWhiteSpace(currentDirectory) ? Environment.CurrentDirectory : Path.GetFullPath(currentDirectory);
        var gitRoot = FindNearestGitRoot(cwd);
        return new ProjectDirectoryResolution(gitRoot ?? cwd, false, gitRoot is not null);
    }

    public static string? FindNearestGitRoot(string startDirectory)
    {
        if (string.IsNullOrWhiteSpace(startDirectory)) return null;
        DirectoryInfo? current;
        try
        {
            current = new DirectoryInfo(Path.GetFullPath(startDirectory));
            if (!current.Exists) current = current.Parent;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }

        while (current is not null)
        {
            if (HasGitMarker(current.FullName)) return current.FullName;
            current = current.Parent;
        }
        return null;
    }

    private static bool HasGitMarker(string directory)
    {
        try
        {
            var marker = Path.Combine(directory, ".git");
            return Directory.Exists(marker) || File.Exists(marker);
        }
        catch { return false; }
    }
}
