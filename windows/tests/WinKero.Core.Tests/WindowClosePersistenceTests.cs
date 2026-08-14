using WinKero.Core.Models;
using WinKero.Core.Services;

namespace WinKero.Core.Tests;

internal static class WindowClosePersistenceTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("window-close.last-window-preserves-closing-snapshot", LastWindowPreservesSnapshot);
        yield return new("window-close.multi-window-persists-only-survivors", MultiWindowPersistsSurvivors);
    }

    private static Task LastWindowPreservesSnapshot()
    {
        var closing = new WindowState { Id = Guid.NewGuid(), Width = 1440, Height = 900 };
        var selected = WindowClosePersistencePolicy.SelectPersistedWindows([closing], closing.Id, closing with { Width = 1600 });

        AssertEx.Equal(1, selected.Count);
        AssertEx.Equal(closing.Id, selected[0].Id);
        AssertEx.Equal(1600d, selected[0].Width);
        return Task.CompletedTask;
    }

    private static Task MultiWindowPersistsSurvivors()
    {
        var closing = new WindowState { Id = Guid.NewGuid(), Width = 1200 };
        var survivor = new WindowState { Id = Guid.NewGuid(), Width = 1500 };
        var selected = WindowClosePersistencePolicy.SelectPersistedWindows([closing, survivor], closing.Id, closing with { Width = 1800 });

        AssertEx.Equal(1, selected.Count);
        AssertEx.Equal(survivor.Id, selected[0].Id);
        AssertEx.Equal(1500d, selected[0].Width);
        return Task.CompletedTask;
    }
}
