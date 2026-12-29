using System.Windows;

namespace Stowage.App.Views;

/// <summary>Dropping of files from Explorer. While they are dragged over an element, <c>IsDragged</c> is set in it.</summary>
public static class FileDrop
{
    public static readonly DependencyProperty IsDraggedProperty = DependencyProperty.RegisterAttached(
        "IsDragged",
        typeof(bool),
        typeof(FileDrop),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsDragged(DependencyObject element) => (bool)element.GetValue(IsDraggedProperty);

    public static void SetIsDragged(DependencyObject element, bool value) => element.SetValue(IsDraggedProperty, value);

    internal static void Over(DependencyObject target, DragEventArgs e, bool isAllowed)
    {
        bool isAccepted = isAllowed && e.Data.GetDataPresent(DataFormats.FileDrop);
        SetIsDragged(target, isAccepted);
        e.Effects = isAccepted ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    internal static string[]? Drop(DependencyObject target, DragEventArgs e, bool isAllowed)
    {
        SetIsDragged(target, false);
        return isAllowed && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths ? paths : null;
    }
}
