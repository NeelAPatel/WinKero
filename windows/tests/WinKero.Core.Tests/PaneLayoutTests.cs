using WinKero.Core.Models;
using WinKero.Core.Panes;

namespace WinKero.Core.Tests;

internal static class PaneLayoutTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("pane.split-right-preserves-target-and-adds-right", SplitRight);
        yield return new("pane.split-up-orders-new-pane-first", SplitUp);
        yield return new("pane.close-collapses-parent", CloseCollapsesParent);
        yield return new("pane.nested-split-preserves-outer-ratio", NestedSplitPreservesOuterRatio);
        yield return new("pane.equalize-recursively-sets-half", EqualizeAll);
        yield return new("pane.set-ratio-rejects-dangerous-extremes", RejectBadRatio);
        yield return new("pane.roundtrip-json-preserves-polymorphic-tree", RoundTrip);
        yield return new("pane.validation-rejects-duplicate-ids", RejectDuplicateIds);
        yield return new("pane.directional-focus-selects-geometric-neighbor", DirectionalFocus);
        yield return new("pane.keyboard-resize-moves-nearest-divider", KeyboardResize);
        yield return new("pane.split-node-preserves-dragged-subtree", SplitNodePreservesSubtree);
    }

    private static Task SplitRight()
    {
        var original = Terminal("pwsh");
        var added = Terminal("cmd");
        var result = PaneLayoutService.Split(original, original.Id, PaneSplitDirection.Right, added, 0.6);
        var split = (SplitPaneNode)result;
        AssertEx.Equal(SplitOrientation.Horizontal, split.Orientation);
        AssertEx.Equal(0.6, split.Ratio);
        AssertEx.Equal(original.Id, split.First.Id);
        AssertEx.Equal(added.Id, split.Second.Id);
        return Task.CompletedTask;
    }

    private static Task SplitUp()
    {
        var original = Terminal("pwsh");
        var added = Terminal("cmd");
        var split = (SplitPaneNode)PaneLayoutService.Split(original, original.Id, PaneSplitDirection.Up, added);
        AssertEx.Equal(SplitOrientation.Vertical, split.Orientation);
        AssertEx.Equal(added.Id, split.First.Id);
        AssertEx.Equal(original.Id, split.Second.Id);
        return Task.CompletedTask;
    }

    private static Task CloseCollapsesParent()
    {
        var left = Terminal("pwsh");
        var right = Terminal("cmd");
        var root = PaneLayoutService.Split(left, left.Id, PaneSplitDirection.Right, right);
        var closed = PaneLayoutService.Close(root, right.Id);
        AssertEx.NotNull(closed);
        AssertEx.Equal(left.Id, closed!.Id);
        return Task.CompletedTask;
    }

    private static Task NestedSplitPreservesOuterRatio()
    {
        var a = Terminal("a");
        var b = Terminal("b");
        var outer = (SplitPaneNode)PaneLayoutService.Split(a, a.Id, PaneSplitDirection.Right, b, 0.72);
        var c = Terminal("c");
        var nested = (SplitPaneNode)PaneLayoutService.Split(outer, a.Id, PaneSplitDirection.Down, c, 0.4);
        AssertEx.Equal(0.72, nested.Ratio);
        var inner = (SplitPaneNode)nested.First;
        AssertEx.Equal(0.4, inner.Ratio);
        return Task.CompletedTask;
    }

    private static Task EqualizeAll()
    {
        var a = Terminal("a");
        var b = Terminal("b");
        var c = Terminal("c");
        var root = PaneLayoutService.Split(a, a.Id, PaneSplitDirection.Right, b, 0.8);
        root = PaneLayoutService.Split(root, b.Id, PaneSplitDirection.Down, c, 0.25);
        var result = (SplitPaneNode)PaneLayoutService.Equalize(root);
        AssertEx.Equal(0.5, result.Ratio);
        AssertEx.Equal(0.5, ((SplitPaneNode)result.Second).Ratio);
        return Task.CompletedTask;
    }

    private static Task RejectBadRatio()
    {
        var a = Terminal("a");
        var b = Terminal("b");
        var split = PaneLayoutService.Split(a, a.Id, PaneSplitDirection.Right, b);
        AssertEx.Throws<ArgumentOutOfRangeException>(() => PaneLayoutService.SetRatio(split, split.Id, 0.01));
        return Task.CompletedTask;
    }

    private static Task RoundTrip()
    {
        var a = Terminal("pwsh");
        var b = File("C:/code/a.cs");
        var root = PaneLayoutService.Split(a, a.Id, PaneSplitDirection.Right, b, 0.63);
        var json = WinKeroJson.Serialize(root);
        var restored = WinKeroJson.Deserialize<PaneNode>(json);
        AssertEx.NotNull(restored);
        AssertEx.True(restored is SplitPaneNode);
        AssertEx.Equal(2, PaneLayoutService.EnumerateLeaves(restored!).Count);
        return Task.CompletedTask;
    }

    private static Task RejectDuplicateIds()
    {
        var id = Guid.NewGuid();
        var a = new ContentPaneNode(id, new TerminalPaneDescriptor("pwsh", "C:/"));
        var b = new ContentPaneNode(id, new FilePaneDescriptor("C:/a.txt"));
        var bad = new SplitPaneNode(Guid.NewGuid(), SplitOrientation.Horizontal, .5, a, b);
        AssertEx.False(PaneLayoutService.Validate(bad, out _));
        return Task.CompletedTask;
    }


    private static Task DirectionalFocus()
    {
        var a = Terminal("a");
        var b = Terminal("b");
        var c = Terminal("c");
        PaneNode root = PaneLayoutService.Split(a, a.Id, PaneSplitDirection.Right, b);
        root = PaneLayoutService.Split(root, b.Id, PaneSplitDirection.Down, c);
        AssertEx.Equal(b.Id, PaneLayoutService.FindAdjacentLeaf(root, a.Id, PaneNavigationDirection.Right));
        AssertEx.Equal(c.Id, PaneLayoutService.FindAdjacentLeaf(root, b.Id, PaneNavigationDirection.Down));
        AssertEx.Equal(a.Id, PaneLayoutService.FindAdjacentLeaf(root, b.Id, PaneNavigationDirection.Left));
        return Task.CompletedTask;
    }

    private static Task KeyboardResize()
    {
        var a = Terminal("a");
        var b = Terminal("b");
        var root = (SplitPaneNode)PaneLayoutService.Split(a, a.Id, PaneSplitDirection.Right, b, 0.5);
        var widerLeft = (SplitPaneNode)PaneLayoutService.ResizeToward(root, a.Id, PaneNavigationDirection.Right, 0.08);
        AssertEx.Equal(0.58, Math.Round(widerLeft.Ratio, 2));
        var widerRight = (SplitPaneNode)PaneLayoutService.ResizeToward(widerLeft, b.Id, PaneNavigationDirection.Left, 0.08);
        AssertEx.Equal(0.50, Math.Round(widerRight.Ratio, 2));
        return Task.CompletedTask;
    }

    private static Task SplitNodePreservesSubtree()
    {
        var a = Terminal("a");
        var b = Terminal("b");
        var draggedA = Terminal("drag-a");
        var draggedB = Terminal("drag-b");
        var dragged = PaneLayoutService.Split(draggedA, draggedA.Id, PaneSplitDirection.Down, draggedB);
        var result = PaneLayoutService.SplitNode(a, a.Id, PaneSplitDirection.Right, dragged);
        AssertEx.Equal(3, PaneLayoutService.EnumerateLeaves(result).Count);
        AssertEx.True(PaneLayoutService.Find(result, dragged.Id) is SplitPaneNode);
        return Task.CompletedTask;
    }

    private static ContentPaneNode Terminal(string profile) => new(Guid.NewGuid(), new TerminalPaneDescriptor(profile, "C:/code"));
    private static ContentPaneNode File(string path) => new(Guid.NewGuid(), new FilePaneDescriptor(path));
}
