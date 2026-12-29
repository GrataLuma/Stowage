using System.Windows;
using System.Windows.Controls;
using Stowage.App.ViewModels;

namespace Stowage.App.Views;

public partial class RestoreView : UserControl
{
    public RestoreView() => InitializeComponent();

    private RestoreViewModel ViewModel => (RestoreViewModel)DataContext;

    private void OnDragOver(object sender, DragEventArgs e) => FileDrop.Over(this, e, ViewModel.IsForm);

    private void OnDragLeave(object sender, DragEventArgs e) => FileDrop.SetIsDragged(this, false);

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (FileDrop.Drop(this, e, ViewModel.IsForm) is { } paths)
        {
            ViewModel.Drop(paths);
        }
    }
}
