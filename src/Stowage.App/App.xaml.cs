using System.Globalization;
using System.Windows;
using Stowage.App.Infrastructure;
using Stowage.App.Localization;
using Stowage.App.ViewModels;
using Stowage.App.Views;
using Stowage.Core.Backup;

namespace Stowage.App;

public partial class App : Application
{
    private readonly CultureInfo _windowsLanguage = CultureInfo.CurrentUICulture;
    private readonly AppSettings _settings = AppSettings.ForCurrentUser();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Palette.Follow(this);
        ApplyLanguage();
        var shell = new WindowsShell();
        var viewModel = new MainViewModel(new BackupService(), shell);
        shell.Owner = new MainWindow(viewModel, _settings.Language, language =>
        {
            _settings.Language = language;
            ApplyLanguage();
        });
        shell.Owner.Show();
    }

    private void ApplyLanguage() => Text.Culture = Languages.Resolve(_settings.Language, _windowsLanguage);
}
