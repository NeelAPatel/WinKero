using WinKero.Core.Models;

namespace WinKero.Core.Services;

/// <summary>
/// Selects the window snapshots that should be written before a window is allowed to close.
/// </summary>
public static class WindowClosePersistencePolicy
{
    public static List<WindowState> SelectPersistedWindows(
        IReadOnlyList<WindowState> openWindowSnapshots,
        Guid closingWindowId,
        WindowState closingSnapshot)
    {
        ArgumentNullException.ThrowIfNull(openWindowSnapshots);
        ArgumentNullException.ThrowIfNull(closingSnapshot);

        if (closingSnapshot.Id != closingWindowId)
            throw new ArgumentException("The closing snapshot does not match the closing window id.", nameof(closingSnapshot));

        var survivors = openWindowSnapshots.Where(window => window.Id != closingWindowId).ToList();
        return survivors.Count == 0 ? [closingSnapshot] : survivors;
    }
}
