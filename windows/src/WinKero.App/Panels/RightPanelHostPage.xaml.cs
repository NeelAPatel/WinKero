using System.Collections.Concurrent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace WinKero.App.Panels;

/// <summary>
/// Keeps live right-panel controls out of the WinRT Frame navigation parameter.
/// Frame receives only a string token; cached panel instances remain managed objects.
/// </summary>
internal static class RightPanelNavigationRegistry
{
    private static readonly ConcurrentDictionary<string, FrameworkElement> Pending =
        new(StringComparer.Ordinal);

    public static string Register(FrameworkElement panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        var token = Guid.NewGuid().ToString("N");
        Pending[token] = panel;
        return token;
    }

    public static bool TryTake(string token, out FrameworkElement? panel)
    {
        if (Pending.TryRemove(token, out var value))
        {
            panel = value;
            return true;
        }

        panel = null;
        return false;
    }

    public static void Release(string token) => Pending.TryRemove(token, out _);
}

/// <summary>
/// XAML-backed Frame page used as navigation chrome around cached Info/Files/Git controls.
/// </summary>
public sealed partial class RightPanelHostPage : Page
{
    public FrameworkElement? Panel { get; private set; }

    public RightPanelHostPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (e.Parameter is not string token ||
            !RightPanelNavigationRegistry.TryTake(token, out var panel) ||
            panel is null)
        {
            return;
        }

        DetachFromParent(panel);
        Panel = panel;
        PanelHost.Children.Clear();
        PanelHost.Children.Add(panel);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        DetachPanel();
        base.OnNavigatedFrom(e);
    }

    public void DetachPanel()
    {
        if (Panel is not null && PanelHost.Children.Contains(Panel))
            PanelHost.Children.Remove(Panel);

        Panel = null;
    }

    private static void DetachFromParent(FrameworkElement panel)
    {
        switch (panel.Parent)
        {
            case Panel parentPanel:
                parentPanel.Children.Remove(panel);
                break;
            case Border border when ReferenceEquals(border.Child, panel):
                border.Child = null;
                break;
            case ContentControl content when ReferenceEquals(content.Content, panel):
                content.Content = null;
                break;
        }
    }
}