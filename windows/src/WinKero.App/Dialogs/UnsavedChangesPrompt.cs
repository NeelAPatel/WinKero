using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinKero.Core.Editor;

namespace WinKero.App.Dialogs;

internal static class UnsavedChangesPrompt
{
    public static async Task<UnsavedCloseDecision> ShowAsync(XamlRoot xamlRoot, IReadOnlyList<string> dirtyPaths, string actionDescription)
    {
        ArgumentNullException.ThrowIfNull(xamlRoot);
        ArgumentNullException.ThrowIfNull(dirtyPaths);
        if (dirtyPaths.Count == 0) return UnsavedCloseDecision.Discard;

        var paths = dirtyPaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var panel = new StackPanel { Spacing = 10, MaxWidth = 560 };
        panel.Children.Add(new TextBlock
        {
            Text = paths.Length == 1
                ? "This document has unsaved changes."
                : $"{paths.Length} documents have unsaved changes.",
            TextWrapping = TextWrapping.Wrap
        });

        var shown = paths.Take(8).ToArray();
        var list = new StackPanel { Spacing = 4 };
        foreach (var path in shown)
            list.Children.Add(new TextBlock { Text = path, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0.78 });
        if (paths.Length > shown.Length)
            list.Children.Add(new TextBlock { Text = $"…and {paths.Length - shown.Length} more", Opacity = 0.62 });
        panel.Children.Add(list);

        panel.Children.Add(new TextBlock
        {
            Text = "Save keeps the current buffers. Discard intentionally closes without saving. Cancel leaves everything open.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.68
        });

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Title = $"Save changes before {actionDescription}?",
            Content = panel,
            PrimaryButtonText = paths.Length == 1 ? "Save" : "Save All",
            SecondaryButtonText = "Discard",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };

        return await dialog.ShowAsync() switch
        {
            ContentDialogResult.Primary => UnsavedCloseDecision.Save,
            ContentDialogResult.Secondary => UnsavedCloseDecision.Discard,
            _ => UnsavedCloseDecision.Cancel
        };
    }
}
