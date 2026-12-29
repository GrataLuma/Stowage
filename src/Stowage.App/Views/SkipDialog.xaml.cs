using System.Windows;
using Stowage.App.Infrastructure;
using Stowage.App.Localization;
using Stowage.Core.Backup;

namespace Stowage.App.Views;

/// <summary>Asks what to do with an item that cannot be backed up. Closing the dialog cancels the backup.</summary>
public partial class SkipDialog : Window
{
    public SkipDialog(SourceProblem problem)
    {
        InitializeComponent();
        PathBox.Text = problem.Path;
        ReasonText.Text = ErrorText.For(problem);
    }

    public static SkipAnswer Ask(Window? owner, SourceProblem problem)
    {
        var dialog = new SkipDialog(problem);
        return dialog.ShowOver(owner) != true ? SkipAnswer.CancelBackup
            : dialog.AllBox.IsChecked == true ? SkipAnswer.SkipAll
            : SkipAnswer.Skip;
    }

    private void OnSkip(object sender, RoutedEventArgs e) => DialogResult = true;
}
