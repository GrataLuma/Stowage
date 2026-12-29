using System.Windows;
using Stowage.App.Localization;

namespace Stowage.App.Views;

public partial class HelpWindow : Window
{
    public HelpWindow()
    {
        InitializeComponent();
        VersionText.Text = Text.Format("HelpVersion", typeof(HelpWindow).Assembly.GetName().Version!.ToString(3));
    }
}
