using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Stowage.App.Views;

/// <summary>
/// Moves the keyboard focus to a button when it appears. Without this, the focus gets lost whenever the form,
/// the progress and the result replace each other.
/// </summary>
public static class AutoFocus
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(AutoFocus),
        new PropertyMetadata(false, (element, _) => ((UIElement)element).IsVisibleChanged += OnVisibleChanged));

    private static readonly RequestBringIntoViewEventHandler StayInPlace = (_, e) => e.Handled = true;

    public static bool GetIsEnabled(UIElement element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(UIElement element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var element = (UIElement)sender;
        if (element.IsVisible)
        {
            element.Dispatcher.BeginInvoke(
                () =>
                {
                    // Do not take the focus from the tabs while the user switches between them.
                    if (element.IsVisible && Keyboard.FocusedElement is not TabItem)
                    {
                        // Do not scroll to the button, because the title above it is more important.
                        element.AddHandler(FrameworkElement.RequestBringIntoViewEvent, StayInPlace);
                        element.Focus();
                        element.RemoveHandler(FrameworkElement.RequestBringIntoViewEvent, StayInPlace);
                    }
                },
                DispatcherPriority.Input);
        }
    }
}
