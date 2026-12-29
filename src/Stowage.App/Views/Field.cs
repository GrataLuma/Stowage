using System.Windows;

namespace Stowage.App.Views;

/// <summary>Marks all fields inside an element whose content has to be corrected.</summary>
public static class Field
{
    public static readonly DependencyProperty IsInvalidProperty = DependencyProperty.RegisterAttached(
        "IsInvalid",
        typeof(bool),
        typeof(Field),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsInvalid(DependencyObject element) => (bool)element.GetValue(IsInvalidProperty);

    public static void SetIsInvalid(DependencyObject element, bool value) => element.SetValue(IsInvalidProperty, value);
}
