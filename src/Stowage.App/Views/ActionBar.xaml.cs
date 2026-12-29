using System.Windows;
using System.Windows.Controls;

namespace Stowage.App.Views;

public partial class ActionBar : UserControl
{
    public static readonly DependencyProperty StartTextProperty =
        DependencyProperty.Register(nameof(StartText), typeof(string), typeof(ActionBar));

    public ActionBar() => InitializeComponent();

    public string? StartText
    {
        get => (string?)GetValue(StartTextProperty);
        set => SetValue(StartTextProperty, value);
    }
}
