using WinKero.Core.Models;

namespace WinKero.Core.Services;

public static class WorkspaceStateService
{
    public static ProjectState CreateProject(string? directory, string shellProfileId)
    {
        var session = CreateTerminalSession(shellProfileId, directory);
        var pinned = !string.IsNullOrWhiteSpace(directory) ? System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables(directory)) : null;
        return new ProjectState
        {
            DirectoryMode = pinned is null ? ProjectDirectoryMode.Automatic : ProjectDirectoryMode.Pinned,
            PinnedDirectory = pinned,
            ResolvedDirectory = pinned,
            AutomaticTitle = pinned is null ? "Project" : System.IO.Path.GetFileName(pinned.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)),
            Sessions = [session],
            SelectedSessionId = session.Id
        };
    }

    public static SessionState CreateTerminalSession(string shellProfileId, string? workingDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(shellProfileId)) throw new ArgumentException("Shell profile ID is required.", nameof(shellProfileId));
        var pane = new ContentPaneNode(Guid.NewGuid(), new TerminalPaneDescriptor(shellProfileId));
        return new SessionState { PaneTree = pane, FocusedPaneId = pane.Id, LastKnownWorkingDirectory = workingDirectory };
    }

    public static ProjectState AddSession(ProjectState project, string shellProfileId, out SessionState session)
    {
        ArgumentNullException.ThrowIfNull(project);
        session = CreateTerminalSession(shellProfileId, project.ResolvedDirectory ?? project.PinnedDirectory);
        return project with { Sessions = [.. project.Sessions, session], SelectedSessionId = session.Id };
    }

    public static ProjectState AddFileSession(ProjectState project, string path, out SessionState session)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is required.", nameof(path));
        var pane = new ContentPaneNode(Guid.NewGuid(), new FilePaneDescriptor(System.IO.Path.GetFullPath(path)));
        session = new SessionState { PaneTree = pane, FocusedPaneId = pane.Id, AutomaticTitle = System.IO.Path.GetFileName(path) };
        return project with { Sessions = [.. project.Sessions, session], SelectedSessionId = session.Id };
    }

    public static ProjectState AddDiffSession(ProjectState project, string path, DiffSourceKind sourceKind, out SessionState session)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is required.", nameof(path));
        var pane = new ContentPaneNode(Guid.NewGuid(), new DiffPaneDescriptor(path, sourceKind));
        session = new SessionState { PaneTree = pane, FocusedPaneId = pane.Id, AutomaticTitle = $"Diff: {System.IO.Path.GetFileName(path)}" };
        return project with { Sessions = [.. project.Sessions, session], SelectedSessionId = session.Id };
    }

    public static ProjectState AddCommitDiffSession(ProjectState project, string commitHash, out SessionState session)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(commitHash)) throw new ArgumentException("Commit hash is required.", nameof(commitHash));
        var normalized = commitHash.Trim();
        var pane = new ContentPaneNode(Guid.NewGuid(), new DiffPaneDescriptor(string.Empty, DiffSourceKind.Commit, normalized, DiffViewMode.Unified, DiffEditMode.Review));
        var shortHash = normalized.Length <= 7 ? normalized : normalized[..7];
        session = new SessionState { PaneTree = pane, FocusedPaneId = pane.Id, AutomaticTitle = $"Commit {shortHash}" };
        return project with { Sessions = [.. project.Sessions, session], SelectedSessionId = session.Id };
    }

    public static ProjectState CloseSession(ProjectState project, Guid sessionId, string fallbackShellProfileId = ShellProfileService.WindowsPowerShell51Id)
    {
        ArgumentNullException.ThrowIfNull(project);
        var sessions = project.Sessions.Where(s => s.Id != sessionId).ToList();
        if (sessions.Count == project.Sessions.Count) return project;
        if (sessions.Count == 0) sessions.Add(CreateTerminalSession(fallbackShellProfileId, project.ResolvedDirectory ?? project.PinnedDirectory));
        var selected = project.SelectedSessionId == sessionId || !sessions.Any(s => s.Id == project.SelectedSessionId)
            ? sessions[Math.Min(Math.Max(0, project.Sessions.FindIndex(s => s.Id == sessionId) - 1), sessions.Count - 1)].Id
            : project.SelectedSessionId;
        return project with { Sessions = sessions, SelectedSessionId = selected };
    }

    public static ProjectState CloseOtherSessions(ProjectState project, Guid keepSessionId)
    {
        var keep = project.Sessions.FirstOrDefault(s => s.Id == keepSessionId) ?? throw new KeyNotFoundException("Session was not found.");
        return project with { Sessions = [keep], SelectedSessionId = keep.Id };
    }

    public static ProjectState CloseSessionsToRight(ProjectState project, Guid sessionId)
    {
        var index = project.Sessions.FindIndex(s => s.Id == sessionId);
        if (index < 0) throw new KeyNotFoundException("Session was not found.");
        var sessions = project.Sessions.Take(index + 1).ToList();
        return project with { Sessions = sessions, SelectedSessionId = sessions.Any(s => s.Id == project.SelectedSessionId) ? project.SelectedSessionId : sessionId };
    }

    public static ProjectState RenameSession(ProjectState project, Guid sessionId, string title)
        => UpdateSession(project, sessionId, s => s with { TitleMode = TitleMode.Manual, ManualTitle = title.Trim() });

    public static ProjectState UseAutomaticSessionTitle(ProjectState project, Guid sessionId)
        => UpdateSession(project, sessionId, s => s with { TitleMode = TitleMode.Automatic, ManualTitle = null });

    public static ProjectState SetAutomaticSessionTitle(ProjectState project, Guid sessionId, string? title)
        => UpdateSession(project, sessionId, s => s with { AutomaticTitle = title });

    public static ProjectState UpdateSession(ProjectState project, Guid sessionId, Func<SessionState, SessionState> update)
    {
        var index = project.Sessions.FindIndex(s => s.Id == sessionId);
        if (index < 0) throw new KeyNotFoundException("Session was not found.");
        var sessions = project.Sessions.ToList();
        sessions[index] = update(sessions[index]);
        return project with { Sessions = sessions };
    }

    public static WindowState AddProject(WindowState window, ProjectState project)
        => window with { Projects = [.. window.Projects, project], SelectedProjectId = project.Id };

    public static WindowState CloseProject(WindowState window, Guid projectId)
    {
        var index = window.Projects.FindIndex(p => p.Id == projectId);
        if (index < 0) return window;
        var projects = window.Projects.Where(p => p.Id != projectId).ToList();
        var selected = window.SelectedProjectId == projectId
            ? projects.Count == 0 ? null : projects[Math.Min(index, projects.Count - 1)].Id
            : window.SelectedProjectId;
        return window with { Projects = projects, SelectedProjectId = selected };
    }

    public static WindowState MoveProject(WindowState window, Guid projectId, int targetIndex)
    {
        var projects = window.Projects.ToList();
        var current = projects.FindIndex(p => p.Id == projectId);
        if (current < 0) throw new KeyNotFoundException("Project was not found.");
        var item = projects[current];
        projects.RemoveAt(current);
        projects.Insert(Math.Clamp(targetIndex, 0, projects.Count), item);
        return window with { Projects = projects };
    }

    public static ProjectState MoveSession(ProjectState project, Guid sessionId, int targetIndex)
    {
        var sessions = project.Sessions.ToList();
        var current = sessions.FindIndex(s => s.Id == sessionId);
        if (current < 0) throw new KeyNotFoundException("Session was not found.");
        var item = sessions[current];
        sessions.RemoveAt(current);
        sessions.Insert(Math.Clamp(targetIndex, 0, sessions.Count), item);
        return project with { Sessions = sessions };
    }

    public static ProjectState RenameProject(ProjectState project, string title) => project with { TitleMode = TitleMode.Manual, ManualTitle = title.Trim() };
    public static ProjectState UseAutomaticProjectTitle(ProjectState project) => project with { TitleMode = TitleMode.Automatic, ManualTitle = null };
    public static ProjectState PinDirectory(ProjectState project, string directory) => project with { DirectoryMode = ProjectDirectoryMode.Pinned, PinnedDirectory = System.IO.Path.GetFullPath(directory), ResolvedDirectory = System.IO.Path.GetFullPath(directory) };
    public static ProjectState UseAutomaticDirectory(ProjectState project) => project with { DirectoryMode = ProjectDirectoryMode.Automatic, PinnedDirectory = null };

    public static ProjectState RetargetPathReferences(ProjectState project, string oldPath, string newPath)
    {
        ArgumentNullException.ThrowIfNull(project);
        var oldFull = System.IO.Path.GetFullPath(oldPath);
        var newFull = System.IO.Path.GetFullPath(newPath);
        var projectRoot = project.ResolvedDirectory ?? project.PinnedDirectory;

        var sessions = project.Sessions.Select(session =>
        {
            var paneTree = RewritePane(session.PaneTree, projectRoot, oldFull, newFull);
            var automaticTitle = session.AutomaticTitle;
            if (paneTree is ContentPaneNode root)
            {
                automaticTitle = root.Content switch
                {
                    FilePaneDescriptor file => System.IO.Path.GetFileName(file.Path),
                    DiffPaneDescriptor { Path.Length: > 0 } diff => $"Diff: {System.IO.Path.GetFileName(diff.Path)}",
                    _ => automaticTitle
                };
            }
            return session with { PaneTree = paneTree, AutomaticTitle = automaticTitle };
        }).ToList();

        return project with { Sessions = sessions };
    }

    private static PaneNode RewritePane(PaneNode node, string? projectRoot, string oldFull, string newFull) => node switch
    {
        ContentPaneNode content => content with { Content = RewriteContent(content.Content, projectRoot, oldFull, newFull) },
        SplitPaneNode split => split with { First = RewritePane(split.First, projectRoot, oldFull, newFull), Second = RewritePane(split.Second, projectRoot, oldFull, newFull) },
        _ => node
    };

    private static PaneContentDescriptor RewriteContent(PaneContentDescriptor content, string? projectRoot, string oldFull, string newFull) => content switch
    {
        FilePaneDescriptor file => file with { Path = RewriteAbsolutePath(file.Path, oldFull, newFull) },
        DiffPaneDescriptor diff when !string.IsNullOrWhiteSpace(diff.Path) => diff with { Path = RewriteDiffPath(diff.Path, projectRoot, oldFull, newFull) },
        _ => content
    };

    private static string RewriteDiffPath(string path, string? projectRoot, string oldFull, string newFull)
    {
        if (System.IO.Path.IsPathFullyQualified(path)) return RewriteAbsolutePath(path, oldFull, newFull);
        if (string.IsNullOrWhiteSpace(projectRoot)) return path;
        var root = System.IO.Path.GetFullPath(projectRoot);
        var absolute = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, path));
        var rewritten = RewriteAbsolutePath(absolute, oldFull, newFull);
        return string.Equals(rewritten, absolute, StringComparison.OrdinalIgnoreCase) ? path : System.IO.Path.GetRelativePath(root, rewritten);
    }

    private static string RewriteAbsolutePath(string path, string oldFull, string newFull)
    {
        var full = System.IO.Path.GetFullPath(path);
        if (string.Equals(full, oldFull, StringComparison.OrdinalIgnoreCase)) return newFull;
        var prefix = oldFull.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return full;
        var relative = System.IO.Path.GetRelativePath(oldFull, full);
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(newFull, relative));
    }
}
