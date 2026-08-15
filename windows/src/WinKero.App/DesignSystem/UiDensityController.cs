using Microsoft.UI.Xaml;
using WinKero.Core.Models;

namespace WinKero.App.DesignSystem;

/// <summary>
/// Applies Microsoft-owned control density resources to a visual subtree.
/// WinKero does not copy or reinterpret Microsoft density values.
/// </summary>
internal static class UiDensityController
{
    private const string CompactResourceUri = "ms-appx:///Microsoft.UI.Xaml/DensityStyles/Compact.xaml";
    private const string LegacyResourceUri = "ms-appx:///DesignSystem/LegacyV011.xaml";

    public static void Apply(FrameworkElement root, UiDensityMode mode)
    {
        ArgumentNullException.ThrowIfNull(root);

        var dictionaries = root.Resources.MergedDictionaries;
        for (var index = dictionaries.Count - 1; index >= 0; index--)
        {
            if (IsProfileDictionary(dictionaries[index]))
                dictionaries.RemoveAt(index);
        }

        if (mode == UiDensityMode.Legacy)
        {
            dictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(LegacyResourceUri)
            });
        }
        else if (mode == UiDensityMode.Compact)
        {
            dictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(CompactResourceUri)
            });
        }
    }

    private static bool IsProfileDictionary(ResourceDictionary dictionary)
        => string.Equals(dictionary.Source?.OriginalString, CompactResourceUri, StringComparison.OrdinalIgnoreCase)
            || string.Equals(dictionary.Source?.OriginalString, LegacyResourceUri, StringComparison.OrdinalIgnoreCase);
}
