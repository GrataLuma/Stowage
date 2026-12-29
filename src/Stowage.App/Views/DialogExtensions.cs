using System.Windows;

namespace Stowage.App.Views;

internal static class DialogExtensions
{
    /// <summary>Shows a dialog above the main window, which is dimmed meanwhile.</summary>
    public static bool? ShowOver(this Window dialog, Window? owner)
    {
        dialog.Owner = owner;
        var main = owner as MainWindow;
        main?.Dim(true);
        try
        {
            return dialog.ShowDialog();
        }
        finally
        {
            main?.Dim(false);
        }
    }
}
