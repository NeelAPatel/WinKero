using WinKero.Core.Models;

namespace WinKero.Core.Panes;

public static class PaneLayoutService
{
    public const double MinimumRatio = 0.10;
    public const double MaximumRatio = 0.90;

    public static PaneNode Split(
        PaneNode root,
        Guid targetLeafId,
        PaneSplitDirection direction,
        ContentPaneNode newPane,
        double ratio = 0.5)
        => SplitNode(root, targetLeafId, direction, newPane, ratio);

    public static PaneNode SplitNode(
        PaneNode root,
        Guid targetLeafId,
        PaneSplitDirection direction,
        PaneNode newNode,
        double ratio = 0.5)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(newNode);
        ValidateRatio(ratio);
        if (Find(root, targetLeafId) is not ContentPaneNode) throw new KeyNotFoundException($"Content pane {targetLeafId} was not found.");

        var existingIds = EnumerateIds(root).ToHashSet();
        if (EnumerateIds(newNode).Any(existingIds.Contains)) throw new InvalidOperationException("The inserted pane subtree contains an ID already present in the destination tree.");

        var replaced = Replace(root, targetLeafId, target =>
        {
            if (target is not ContentPaneNode) throw new InvalidOperationException("Only content panes can be split.");
            var orientation = direction is PaneSplitDirection.Left or PaneSplitDirection.Right ? SplitOrientation.Horizontal : SplitOrientation.Vertical;
            var newFirst = direction is PaneSplitDirection.Left or PaneSplitDirection.Up;
            return new SplitPaneNode(Guid.NewGuid(), orientation, ratio, newFirst ? newNode : target, newFirst ? target : newNode);
        }, out var found);

        if (!found) throw new KeyNotFoundException($"Pane {targetLeafId} was not found.");
        return replaced;
    }

    public static Guid? FindAdjacentLeaf(PaneNode root, Guid currentLeafId, PaneNavigationDirection direction)
    {
        ArgumentNullException.ThrowIfNull(root);
        var bounds = new Dictionary<Guid, PaneBounds>();
        CollectBounds(root, new PaneBounds(0, 0, 1, 1), bounds);
        if (!bounds.TryGetValue(currentLeafId, out var current)) return null;

        var cx = current.X + current.Width / 2;
        var cy = current.Y + current.Height / 2;
        Guid? best = null;
        var bestScore = double.MaxValue;
        foreach (var (id, candidate) in bounds)
        {
            if (id == currentLeafId) continue;
            var x = candidate.X + candidate.Width / 2;
            var y = candidate.Y + candidate.Height / 2;
            var primary = direction switch
            {
                PaneNavigationDirection.Left when x < cx => cx - x,
                PaneNavigationDirection.Right when x > cx => x - cx,
                PaneNavigationDirection.Up when y < cy => cy - y,
                PaneNavigationDirection.Down when y > cy => y - cy,
                _ => double.NaN
            };
            if (double.IsNaN(primary)) continue;
            var orthogonal = direction is PaneNavigationDirection.Left or PaneNavigationDirection.Right ? Math.Abs(y - cy) : Math.Abs(x - cx);
            var overlaps = direction is PaneNavigationDirection.Left or PaneNavigationDirection.Right
                ? IntervalsOverlap(current.Y, current.Y + current.Height, candidate.Y, candidate.Y + candidate.Height)
                : IntervalsOverlap(current.X, current.X + current.Width, candidate.X, candidate.X + candidate.Width);
            var score = primary * 10 + orthogonal + (overlaps ? 0 : 10);
            if (score < bestScore) { bestScore = score; best = id; }
        }
        return best;
    }

    public static PaneNode ResizeToward(PaneNode root, Guid focusedLeafId, PaneNavigationDirection direction, double delta = 0.05)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (delta <= 0 || double.IsNaN(delta) || double.IsInfinity(delta)) throw new ArgumentOutOfRangeException(nameof(delta));
        if (Find(root, focusedLeafId) is not ContentPaneNode) throw new KeyNotFoundException($"Content pane {focusedLeafId} was not found.");
        var resized = ResizeRecursive(root, focusedLeafId, direction, Math.Min(delta, 0.25), out _);
        return resized;
    }

    public static PaneNode? Close(PaneNode root, Guid targetLeafId)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (root.Id == targetLeafId)
            return root is ContentPaneNode ? null : throw new InvalidOperationException("Cannot directly close a split node.");

        return CloseRecursive(root, targetLeafId, out _);
    }

    public static PaneNode Equalize(PaneNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return root switch
        {
            SplitPaneNode split => split with
            {
                Ratio = 0.5,
                First = Equalize(split.First),
                Second = Equalize(split.Second)
            },
            _ => root
        };
    }

    public static PaneNode SetRatio(PaneNode root, Guid splitId, double ratio)
    {
        ArgumentNullException.ThrowIfNull(root);
        ValidateRatio(ratio);
        var result = Replace(root, splitId, node => node switch
        {
            SplitPaneNode split => split with { Ratio = ratio },
            _ => throw new InvalidOperationException("Target pane is not a split node.")
        }, out var found);
        if (!found) throw new KeyNotFoundException($"Split {splitId} was not found.");
        return result;
    }

    public static PaneNode? Find(PaneNode? root, Guid id)
    {
        if (root is null) return null;
        if (root.Id == id) return root;
        return root is SplitPaneNode split ? Find(split.First, id) ?? Find(split.Second, id) : null;
    }

    public static IReadOnlyList<ContentPaneNode> EnumerateLeaves(PaneNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var result = new List<ContentPaneNode>();
        Walk(root, result);
        return result;
    }

    public static bool Validate(PaneNode? root, out string? error)
    {
        if (root is null)
        {
            error = "Pane tree is null.";
            return false;
        }

        var ids = new HashSet<Guid>();
        return ValidateNode(root, ids, out error);
    }

    private static bool ValidateNode(PaneNode node, HashSet<Guid> ids, out string? error)
    {
        if (node.Id == Guid.Empty)
        {
            error = "Pane ID cannot be empty.";
            return false;
        }
        if (!ids.Add(node.Id))
        {
            error = $"Duplicate pane ID {node.Id}.";
            return false;
        }

        switch (node)
        {
            case ContentPaneNode content when content.Content is null:
                error = $"Content pane {node.Id} has no content descriptor.";
                return false;
            case SplitPaneNode split:
                if (split.Ratio < MinimumRatio || split.Ratio > MaximumRatio)
                {
                    error = $"Split {node.Id} has invalid ratio {split.Ratio}.";
                    return false;
                }
                if (!ValidateNode(split.First, ids, out error)) return false;
                if (!ValidateNode(split.Second, ids, out error)) return false;
                break;
        }

        error = null;
        return true;
    }

    private static PaneNode ResizeRecursive(PaneNode node, Guid targetId, PaneNavigationDirection direction, double delta, out bool changed)
    {
        changed = false;
        if (node is not SplitPaneNode split) return node;

        var inFirst = Find(split.First, targetId) is not null;
        var inSecond = !inFirst && Find(split.Second, targetId) is not null;
        if (!inFirst && !inSecond) return node;

        var child = inFirst ? split.First : split.Second;
        var resizedChild = ResizeRecursive(child, targetId, direction, delta, out var childChanged);
        if (childChanged)
        {
            changed = true;
            return inFirst ? split with { First = resizedChild } : split with { Second = resizedChild };
        }

        var adjustment = (split.Orientation, direction, inFirst, inSecond) switch
        {
            (SplitOrientation.Horizontal, PaneNavigationDirection.Right, true, _) => delta,
            (SplitOrientation.Horizontal, PaneNavigationDirection.Left, _, true) => -delta,
            (SplitOrientation.Vertical, PaneNavigationDirection.Down, true, _) => delta,
            (SplitOrientation.Vertical, PaneNavigationDirection.Up, _, true) => -delta,
            _ => 0
        };
        if (adjustment == 0) return node;
        var ratio = Math.Clamp(split.Ratio + adjustment, MinimumRatio, MaximumRatio);
        if (Math.Abs(ratio - split.Ratio) < 0.0001) return node;
        changed = true;
        return split with { Ratio = ratio };
    }

    private static IEnumerable<Guid> EnumerateIds(PaneNode node)
    {
        yield return node.Id;
        if (node is not SplitPaneNode split) yield break;
        foreach (var id in EnumerateIds(split.First)) yield return id;
        foreach (var id in EnumerateIds(split.Second)) yield return id;
    }

    private static void CollectBounds(PaneNode node, PaneBounds bounds, IDictionary<Guid, PaneBounds> result)
    {
        if (node is ContentPaneNode) { result[node.Id] = bounds; return; }
        var split = (SplitPaneNode)node;
        if (split.Orientation == SplitOrientation.Horizontal)
        {
            var firstWidth = bounds.Width * split.Ratio;
            CollectBounds(split.First, bounds with { Width = firstWidth }, result);
            CollectBounds(split.Second, new PaneBounds(bounds.X + firstWidth, bounds.Y, bounds.Width - firstWidth, bounds.Height), result);
        }
        else
        {
            var firstHeight = bounds.Height * split.Ratio;
            CollectBounds(split.First, bounds with { Height = firstHeight }, result);
            CollectBounds(split.Second, new PaneBounds(bounds.X, bounds.Y + firstHeight, bounds.Width, bounds.Height - firstHeight), result);
        }
    }

    private static bool IntervalsOverlap(double a1, double a2, double b1, double b2) => Math.Max(a1, b1) < Math.Min(a2, b2);
    private sealed record PaneBounds(double X, double Y, double Width, double Height);

    private static PaneNode CloseRecursive(PaneNode node, Guid targetId, out bool found)
    {
        found = false;
        if (node is not SplitPaneNode split) return node;

        if (split.First.Id == targetId)
        {
            if (split.First is not ContentPaneNode) throw new InvalidOperationException("Only leaf content panes can be closed.");
            found = true;
            return split.Second;
        }
        if (split.Second.Id == targetId)
        {
            if (split.Second is not ContentPaneNode) throw new InvalidOperationException("Only leaf content panes can be closed.");
            found = true;
            return split.First;
        }

        var first = CloseRecursive(split.First, targetId, out var inFirst);
        if (inFirst)
        {
            found = true;
            return split with { First = first };
        }

        var second = CloseRecursive(split.Second, targetId, out var inSecond);
        if (inSecond)
        {
            found = true;
            return split with { Second = second };
        }

        return split;
    }

    private static PaneNode Replace(PaneNode node, Guid targetId, Func<PaneNode, PaneNode> replace, out bool found)
    {
        if (node.Id == targetId)
        {
            found = true;
            return replace(node);
        }

        if (node is SplitPaneNode split)
        {
            var first = Replace(split.First, targetId, replace, out var inFirst);
            if (inFirst)
            {
                found = true;
                return split with { First = first };
            }

            var second = Replace(split.Second, targetId, replace, out var inSecond);
            if (inSecond)
            {
                found = true;
                return split with { Second = second };
            }
        }

        found = false;
        return node;
    }

    private static void Walk(PaneNode node, List<ContentPaneNode> result)
    {
        switch (node)
        {
            case ContentPaneNode leaf:
                result.Add(leaf);
                break;
            case SplitPaneNode split:
                Walk(split.First, result);
                Walk(split.Second, result);
                break;
        }
    }

    private static void ValidateRatio(double ratio)
    {
        if (double.IsNaN(ratio) || double.IsInfinity(ratio) || ratio < MinimumRatio || ratio > MaximumRatio)
            throw new ArgumentOutOfRangeException(nameof(ratio), ratio, $"Split ratio must be between {MinimumRatio:P0} and {MaximumRatio:P0}.");
    }
}
