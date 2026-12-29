using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Stowage.App.Localization;
using Stowage.App.ViewModels;

namespace Stowage.App.Views;

public partial class MainWindow : Window
{
    private const double CompactWidth = 900;

    private readonly MainViewModel _viewModel;
    private readonly Action<string?> _changeLanguage;
    private readonly IReadOnlyList<Language> _languages = Languages.Choices;
    private bool _isClosing;

    public MainWindow(MainViewModel viewModel, string? selectedLanguage, Action<string?> changeLanguage)
    {
        _viewModel = viewModel;
        _changeLanguage = changeLanguage;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Language = XmlLanguage.GetLanguage(Text.Culture.Name);
        DataContext = viewModel;
        LanguageBox.ItemsSource = _languages;
        LanguageBox.SelectedItem = _languages.FirstOrDefault(language => language.Culture == selectedLanguage) ?? _languages[0];
    }

    /// <summary>Makes it clear that a dialog has to be answered first.</summary>
    internal void Dim(bool isDimmed) => Shade.Visibility = isDimmed ? Visibility.Visible : Visibility.Collapsed;

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Layout.SetIsCompact(this, sizeInfo.NewSize.Width < CompactWidth);
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!_viewModel.IsRunning)
        {
            return;
        }

        // Stay open until the unfinished files are removed.
        e.Cancel = true;
        if (_isClosing || new CloseDialog().ShowOver(this) != true)
        {
            return;
        }

        _isClosing = true;
        await _viewModel.CancelAsync();
        Close();
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        // The first selection comes from the constructor.
        if (IsLoaded && LanguageBox.SelectedItem is Language selected)
        {
            _changeLanguage(selected.Culture);
            Language = XmlLanguage.GetLanguage(Text.Culture.Name);
            _languages[0].RefreshName();
            _viewModel.RefreshTexts();
        }
    }

    private void OnHelp(object sender, RoutedEventArgs e) => new HelpWindow().ShowOver(this);
}
