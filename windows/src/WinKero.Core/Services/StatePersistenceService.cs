using WinKero.Core.Models;
using WinKero.Core.Panes;

namespace WinKero.Core.Services;

public static class StatePersistenceService
{
    public static AppState MigrateAndValidate(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.SchemaVersion > AppState.CurrentSchemaVersion)
            throw new InvalidDataException($"State schema {state.SchemaVersion} is newer than supported schema {AppState.CurrentSchemaVersion}.");

        var windows = new List<WindowState>();
        foreach (var window in state.Windows)
        {
            var projects = new List<ProjectState>();
            foreach (var project in window.Projects)
            {
                var sessions = project.Sessions
                    .Where(s => PaneLayoutService.Validate(s.PaneTree, out _))
                    .Select(s => s with
                    {
                        FocusedPaneId = s.FocusedPaneId is { } f && PaneLayoutService.Find(s.PaneTree, f) is ContentPaneNode ? f : PaneLayoutService.EnumerateLeaves(s.PaneTree).FirstOrDefault()?.Id,
                        ZoomedPaneId = s.ZoomedPaneId is { } z && PaneLayoutService.Find(s.PaneTree, z) is ContentPaneNode ? z : null
                    })
                    .ToList();

                var selectedSession = project.SelectedSessionId is { } sid && sessions.Any(s => s.Id == sid)
                    ? project.SelectedSessionId
                    : sessions.FirstOrDefault()?.Id;
                projects.Add(project with { Sessions = sessions, SelectedSessionId = selectedSession });
            }

            var selectedProject = window.SelectedProjectId is { } pid && projects.Any(p => p.Id == pid)
                ? window.SelectedProjectId
                : projects.FirstOrDefault()?.Id;
            windows.Add(window with
            {
                Projects = projects,
                SelectedProjectId = selectedProject,
                LeftSidebarWidth = Math.Clamp(window.LeftSidebarWidth, 160, 360),
                RightSidebarWidth = Math.Clamp(window.RightSidebarWidth, 280, 520),
                Width = Math.Max(window.Width, 720),
                Height = Math.Max(window.Height, 480)
            });
        }

        return state with { SchemaVersion = AppState.CurrentSchemaVersion, Windows = windows };
    }
}
