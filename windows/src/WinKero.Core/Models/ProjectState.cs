namespace WinKero.Core.Models;

public enum TitleMode { Automatic, Manual }
public enum ProjectDirectoryMode { Automatic, Pinned }

public sealed record SessionState
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public TitleMode TitleMode { get; init; } = TitleMode.Automatic;
    public string? ManualTitle { get; init; }
    public string? AutomaticTitle { get; init; }
    public PaneNode PaneTree { get; init; } = new ContentPaneNode(Guid.NewGuid(), new TerminalPaneDescriptor("builtin:powershell-5"));
    public Guid? FocusedPaneId { get; init; }
    public Guid? ZoomedPaneId { get; init; }
    public string? LastKnownWorkingDirectory { get; init; }
    public DateTimeOffset LastActivatedUtc { get; init; } = DateTimeOffset.UtcNow;

    public string DisplayTitle => TitleMode == TitleMode.Manual && !string.IsNullOrWhiteSpace(ManualTitle)
        ? ManualTitle.Trim()
        : string.IsNullOrWhiteSpace(AutomaticTitle) ? "Terminal" : AutomaticTitle.Trim();
}

public sealed record ProjectState
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public TitleMode TitleMode { get; init; } = TitleMode.Automatic;
    public string? ManualTitle { get; init; }
    public string? AutomaticTitle { get; init; }
    public ProjectDirectoryMode DirectoryMode { get; init; } = ProjectDirectoryMode.Automatic;
    public string? PinnedDirectory { get; init; }
    public string? ResolvedDirectory { get; init; }
    public List<SessionState> Sessions { get; init; } = [];
    public Guid? SelectedSessionId { get; init; }

    public string DisplayTitle
    {
        get
        {
            if (TitleMode == TitleMode.Manual && !string.IsNullOrWhiteSpace(ManualTitle)) return ManualTitle.Trim();
            if (!string.IsNullOrWhiteSpace(AutomaticTitle)) return AutomaticTitle.Trim();
            var path = DirectoryMode == ProjectDirectoryMode.Pinned ? PinnedDirectory : ResolvedDirectory;
            return string.IsNullOrWhiteSpace(path) ? "Project" : System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
        }
    }
}

public enum RightPanelKind { Info, Files, Git }

public sealed record WindowState
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public List<ProjectState> Projects { get; init; } = [];
    public Guid? SelectedProjectId { get; init; }
    public bool LeftSidebarVisible { get; init; } = true;
    public bool RightSidebarVisible { get; init; } = true;
    public double LeftSidebarWidth { get; init; } = 200;
    public double RightSidebarWidth { get; init; } = 340;
    public RightPanelKind SelectedRightPanel { get; init; } = RightPanelKind.Info;
    public double Width { get; init; } = 1280;
    public double Height { get; init; } = 800;
    public int? X { get; init; }
    public int? Y { get; init; }
    public bool Maximized { get; init; }
}

public sealed record AppState
{
    public const int CurrentSchemaVersion = 1;
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public List<WindowState> Windows { get; init; } = [];
}
