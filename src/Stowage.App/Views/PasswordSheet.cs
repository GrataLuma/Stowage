using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using Stowage.App.Localization;

namespace Stowage.App.Views;

/// <summary>The page with a password for printing.</summary>
internal static class PasswordSheet
{
    public static FlowDocument Create(string password, DateTime printed)
    {
        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            Foreground = Brushes.Black,
            Background = Brushes.White,
            PagePadding = new Thickness(72),
            ColumnWidth = double.PositiveInfinity,
            TextAlignment = TextAlignment.Left,
            Language = XmlLanguage.GetLanguage(Text.Culture.Name),
        };
        document.Blocks.Add(new Paragraph(new Run(Text.Get("PrintTitle"))) { FontSize = 24, FontWeight = FontWeights.SemiBold });
        document.Blocks.Add(new Paragraph(new Run(password))
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 22,
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 24, 0, 24),
        });
        document.Blocks.Add(new Paragraph(new Run(Text.Get("PrintSpelling"))));
        document.Blocks.Add(new Paragraph(new Run(Text.Get("PrintAdvice"))) { FontWeight = FontWeights.SemiBold });
        document.Blocks.Add(new Paragraph(new Run(Text.Get("PrintHowTo"))));
        document.Blocks.Add(new Paragraph(new Run(Text.Format("PrintDate", printed.ToString("g", CultureInfo.CurrentCulture)))) { Foreground = Brushes.DimGray });
        return document;
    }
}
