using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Stowage.App.Views;

/// <summary>A password box that supports binding and can show its content.</summary>
public partial class PasswordField : UserControl
{
    public static readonly DependencyProperty PasswordProperty = DependencyProperty.Register(
        nameof(Password),
        typeof(string),
        typeof(PasswordField),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (field, _) => ((PasswordField)field).ShowPassword()));

    public static readonly DependencyProperty IsRevealedProperty = DependencyProperty.Register(
        nameof(IsRevealed),
        typeof(bool),
        typeof(PasswordField),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (field, _) => ((PasswordField)field).ShowPassword()));

    public static readonly DependencyProperty HasEyeProperty = DependencyProperty.Register(
        nameof(HasEye),
        typeof(bool),
        typeof(PasswordField),
        new PropertyMetadata(false, (field, _) => ((PasswordField)field).ShowEye()));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label),
        typeof(string),
        typeof(PasswordField),
        new PropertyMetadata("", (field, _) => ((PasswordField)field).SetLabel()));

    public PasswordField() => InitializeComponent();

    public string Password
    {
        get => (string)GetValue(PasswordProperty);
        set => SetValue(PasswordProperty, value);
    }

    public bool IsRevealed
    {
        get => (bool)GetValue(IsRevealedProperty);
        set => SetValue(IsRevealedProperty, value);
    }

    /// <summary>Has a button that shows and hides the password.</summary>
    public bool HasEye
    {
        get => (bool)GetValue(HasEyeProperty);
        set => SetValue(HasEyeProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    private void ShowPassword()
    {
        HiddenBox.Visibility = IsRevealed ? Visibility.Collapsed : Visibility.Visible;
        VisibleBox.Visibility = IsRevealed ? Visibility.Visible : Visibility.Collapsed;
        if (HiddenBox.Password != Password)
        {
            HiddenBox.Password = Password;
        }

        // The text box holds the password only while it is visible, because screen readers can read it.
        string visible = IsRevealed ? Password : "";
        if (VisibleBox.Text != visible)
        {
            VisibleBox.Text = visible;
        }
    }

    private void ShowEye()
    {
        Eye.Visibility = HasEye ? Visibility.Visible : Visibility.Collapsed;
        HiddenBox.Padding = VisibleBox.Padding = HasEye ? new Thickness(14, 8, 48, 8) : new Thickness(14, 8, 14, 8);
    }

    private void SetLabel()
    {
        AutomationProperties.SetName(HiddenBox, Label);
        AutomationProperties.SetName(VisibleBox, Label);
    }

    private void OnHiddenChanged(object sender, RoutedEventArgs e)
    {
        if (!IsRevealed)
        {
            Password = HiddenBox.Password;
        }
    }

    private void OnVisibleChanged(object sender, TextChangedEventArgs e)
    {
        if (IsRevealed)
        {
            Password = VisibleBox.Text;
        }
    }
}
