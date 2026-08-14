using WinKero.Core.Models;
using WinKero.Core.Services;

namespace WinKero.Core.Tests;

internal static class WorkspaceStateTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("workspace.new-project-starts-with-one-terminal-session", NewProject);
        yield return new("workspace.close-selected-session-selects-survivor", CloseSelectedSession);
        yield return new("workspace.close-final-session-creates-fresh-terminal", CloseFinalSession);
        yield return new("workspace.project-reorder-is-stable", ReorderProject);
        yield return new("workspace.commit-diff-session-is-readonly-and-pinned", CommitDiffSession);
        yield return new("workspace.rename-retargets-open-file-and-diff-paths", RenameRetargetsPaths);
    }

    private static Task NewProject()
    {
        var project = WorkspaceStateService.CreateProject(@"C:\Code\WinKero", "builtin:powershell-7");
        AssertEx.Equal(1, project.Sessions.Count);
        AssertEx.Equal(project.Sessions[0].Id, project.SelectedSessionId!.Value);
        AssertEx.Equal(ProjectDirectoryMode.Pinned, project.DirectoryMode);
        return Task.CompletedTask;
    }

    private static Task CloseSelectedSession()
    {
        var project = WorkspaceStateService.CreateProject(@"C:\Code", "builtin:powershell-7");
        project = WorkspaceStateService.AddSession(project, "builtin:cmd", out var second);
        project = WorkspaceStateService.CloseSession(project, second.Id);
        AssertEx.Equal(1, project.Sessions.Count);
        AssertEx.Equal(project.Sessions[0].Id, project.SelectedSessionId!.Value);
        return Task.CompletedTask;
    }

    private static Task CloseFinalSession()
    {
        var project = WorkspaceStateService.CreateProject(@"C:\Code", "builtin:powershell-7");
        var only = project.Sessions[0].Id;
        project = WorkspaceStateService.CloseSession(project, only, "builtin:cmd");
        AssertEx.Equal(1, project.Sessions.Count);
        var descriptor = ((ContentPaneNode)project.Sessions[0].PaneTree).Content as TerminalPaneDescriptor;
        AssertEx.Equal("builtin:cmd", descriptor!.ProfileId);
        return Task.CompletedTask;
    }

    private static Task CommitDiffSession()
    {
        var project = WorkspaceStateService.CreateProject(@"C:\Code", "builtin:cmd");
        project = WorkspaceStateService.AddCommitDiffSession(project, "0123456789abcdef", out var session);
        var descriptor = ((ContentPaneNode)session.PaneTree).Content as DiffPaneDescriptor;
        AssertEx.Equal(DiffSourceKind.Commit, descriptor!.Source);
        AssertEx.Equal("0123456789abcdef", descriptor.Commit!);
        AssertEx.Equal(DiffEditMode.Review, descriptor.EditMode);
        AssertEx.Equal("Commit 0123456", session.AutomaticTitle!);
        return Task.CompletedTask;
    }

    private static Task ReorderProject()
    {
        var a = WorkspaceStateService.CreateProject(@"C:\A", "builtin:cmd");
        var b = WorkspaceStateService.CreateProject(@"C:\B", "builtin:cmd");
        var c = WorkspaceStateService.CreateProject(@"C:\C", "builtin:cmd");
        var window = new WindowState { Projects = [a, b, c], SelectedProjectId = b.Id };
        window = WorkspaceStateService.MoveProject(window, c.Id, 0);
        AssertEx.Equal(c.Id, window.Projects[0].Id);
        AssertEx.Equal(b.Id, window.SelectedProjectId!.Value);
        return Task.CompletedTask;
    }

    private static Task RenameRetargetsPaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "winkero-path-test-" + Guid.NewGuid().ToString("N"));
        var oldFolder = Path.Combine(root, "old");
        var newFolder = Path.Combine(root, "renamed");
        var oldFile = Path.Combine(oldFolder, "sample.cs");
        var newFile = Path.Combine(newFolder, "sample.cs");

        var project = WorkspaceStateService.CreateProject(root, "builtin:cmd");
        project = WorkspaceStateService.AddFileSession(project, oldFile, out var fileSession);
        project = WorkspaceStateService.AddDiffSession(project, Path.Combine("old", "sample.cs"), DiffSourceKind.WorkingTree, out var diffSession);

        project = WorkspaceStateService.RetargetPathReferences(project, oldFolder, newFolder);

        var file = (FilePaneDescriptor)((ContentPaneNode)project.Sessions.Single(s => s.Id == fileSession.Id).PaneTree).Content;
        var diff = (DiffPaneDescriptor)((ContentPaneNode)project.Sessions.Single(s => s.Id == diffSession.Id).PaneTree).Content;
        AssertEx.Equal(Path.GetFullPath(newFile), file.Path);
        AssertEx.Equal(Path.Combine("renamed", "sample.cs"), diff.Path);
        AssertEx.Equal("sample.cs", project.Sessions.Single(s => s.Id == fileSession.Id).AutomaticTitle!);
        return Task.CompletedTask;
    }
}
