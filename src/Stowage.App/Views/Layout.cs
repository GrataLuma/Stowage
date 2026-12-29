using System.Windows;

namespace Stowage.App.Views;

/// <summary>Tells everything in a window that there is not enough room for the wide layout.</summary>
public static class Layout
{
    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.RegisterAttached(
        "IsCompact",
        typeof(bool),
        typeof(Layout),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsCompact(DependencyObject element) => (bool)element.GetValue(IsCompactProperty);

    public static void SetIsCompact(DependencyObject element, bool value) => element.SetValue(IsCompactProperty, value);
}
