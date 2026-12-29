using System.Windows;

namespace Stowage.App.Views;

/// <summary>Asks whether to close the application although an operation is running.</summary>
public partial class CloseDialog : Window
{
    public CloseDialog() => InitializeComponent();

    private void OnClose(object sender, RoutedEventArgs e) => DialogResult = true;
}
