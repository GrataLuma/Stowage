using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Stowage.App.Infrastructure;

/// <summary>Shows an element for true, a non-empty text or any other object.</summary>
public sealed class VisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool isSet = value switch
        {
            bool flag => flag,
            string text => text.Length > 0,
            _ => value is not null,
        };
        return isSet != Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
