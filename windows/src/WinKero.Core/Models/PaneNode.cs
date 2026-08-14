using System.Text.Json.Serialization;

namespace WinKero.Core.Models;

public enum SplitOrientation { Horizontal, Vertical }
public enum PaneSplitDirection { Left, Right, Up, Down }
public enum PaneNavigationDirection { Left, Right, Up, Down }

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(SplitPaneNode), "split")]
[JsonDerivedType(typeof(ContentPaneNode), "content")]
public abstract record PaneNode(Guid Id);

public sealed record SplitPaneNode(
    Guid Id,
    SplitOrientation Orientation,
    double Ratio,
    PaneNode First,
    PaneNode Second) : PaneNode(Id);

public sealed record ContentPaneNode(Guid Id, PaneContentDescriptor Content) : PaneNode(Id);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$content")]
[JsonDerivedType(typeof(TerminalPaneDescriptor), "terminal")]
[JsonDerivedType(typeof(FilePaneDescriptor), "file")]
[JsonDerivedType(typeof(DiffPaneDescriptor), "diff")]
public abstract record PaneContentDescriptor;

public sealed record TerminalPaneDescriptor(
    string ProfileId,
    string? WorkingDirectory = null,
    bool IsElevated = false,
    bool RestoreHistory = false) : PaneContentDescriptor;

public sealed record FilePaneDescriptor(
    string Path,
    int? Line = null,
    int? Column = null) : PaneContentDescriptor;

public enum DiffSourceKind { WorkingTree, Staged, Commit }
public enum DiffViewMode { Unified, Split }
public enum DiffEditMode { Review, Edit }

public sealed record DiffPaneDescriptor(
    string Path,
    DiffSourceKind Source = DiffSourceKind.WorkingTree,
    string? Commit = null,
    DiffViewMode ViewMode = DiffViewMode.Unified,
    DiffEditMode EditMode = DiffEditMode.Review) : PaneContentDescriptor;
