using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Stowage.App.Views;

/// <summary>Where the files come from or where they go: an icon, a path, buttons that choose it, and what is known about it.</summary>
public partial class PathCard : UserControl
{
    public static readonly DependencyProperty TitleProperty = Register<string>(nameof(Title));

    public static readonly DependencyProperty HintProperty = Register<string>(nameof(Hint));

    public static readonly DependencyProperty IconProperty = Register<Geometry>(nameof(Icon));

    public static readonly DependencyProperty IsLockedProperty = Register<bool>(nameof(IsLocked));

    public static readonly DependencyProperty PathProperty = DependencyProperty.Register(
        nameof(Path),
        typeof(string),
        typeof(PathCard),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty PathIdProperty = Register<string>(nameof(PathId));

    public static readonly DependencyProperty ButtonsProperty = Register<object>(nameof(Buttons));

    public static readonly DependencyProperty NoteProperty = Register<string>(nameof(Note));

    public static readonly DependencyProperty DetailsProperty = Register<string>(nameof(Details));

    public static readonly DependencyProperty ErrorProperty = DependencyProperty.Register(
        nameof(Error),
        typeof(string),
        typeof(PathCard),
        new PropertyMetadata(null, (card, e) => Field.SetIsInvalid(card, !string.IsNullOrEmpty((string?)e.NewValue))));

    public static readonly DependencyProperty IsBusyProperty = Register<bool>(nameof(IsBusy));

    public PathCard() => InitializeComponent();

    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Hint
    {
        get => (string?)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public Geometry? Icon
    {
        get => (Geometry?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>The card is about the encrypted backup, not about the open files of the user.</summary>
    public bool IsLocked
    {
        get => (bool)GetValue(IsLockedProperty);
        set => SetValue(IsLockedProperty, value);
    }

    public string Path
    {
        get => (string)GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    /// <summary>Automation id of the path. What is below it has the same one with a suffix.</summary>
    public string? PathId
    {
        get => (string?)GetValue(PathIdProperty);
        set => SetValue(PathIdProperty, value);
    }

    public object? Buttons
    {
        get => GetValue(ButtonsProperty);
        set => SetValue(ButtonsProperty, value);
    }

    public string? Note
    {
        get => (string?)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    /// <summary>More lines below the note.</summary>
    public string? Details
    {
        get => (string?)GetValue(DetailsProperty);
        set => SetValue(DetailsProperty, value);
    }

    public string? Error
    {
        get => (string?)GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    /// <summary>The information for the note is being collected.</summary>
    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    private static DependencyProperty Register<T>(string name) => DependencyProperty.Register(name, typeof(T), typeof(PathCard));
}
