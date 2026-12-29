using System.Globalization;
using System.Resources;
using System.Windows.Data;
using System.Windows.Markup;
using Stowage.App.Infrastructure;

namespace Stowage.App.Localization;

/// <summary>Texts of the user interface in the current language, see <see cref="Languages"/>.</summary>
public static class Text
{
    private static readonly ResourceManager Resources = new("Stowage.App.Localization.Strings", typeof(Text).Assembly);

    private static CultureInfo? _culture;

    /// <summary>
    /// The current language. Not <see cref="CultureInfo.CurrentUICulture"/>, because an operation that is already
    /// running would keep its previous value.
    /// </summary>
    public static CultureInfo Culture
    {
        get => _culture ?? CultureInfo.CurrentUICulture;
        set
        {
            _culture = value;
            TextSource.Instance.Refresh();
        }
    }

    public static string Get(string key) =>
        Resources.GetString(key, Culture)
        ?? throw new ArgumentException($"The text '{key}' does not exist.", nameof(key));

    public static string Format(string key, params object[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), arguments);

    public static string Number(long value) => value.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>File size in the same units as Windows Explorer.</summary>
    public static string Size(long bytes)
    {
        string[] units = Get("SizeUnits").Split(' ');
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        string format = unit == 0 || value >= 100 ? "N0" : value >= 10 ? "N1" : "N2";
        return $"{value.ToString(format, CultureInfo.CurrentCulture)} {units[unit]}";
    }
}

/// <summary>Lets bindings read texts by their keys and follow a change of the language.</summary>
public sealed class TextSource : ObservableObject
{
    private TextSource()
    {
    }

    public static TextSource Instance { get; } = new();

    public string this[string key] => Text.Get(key);

    internal void Refresh() => OnPropertyChanged(Binding.IndexerName);
}

/// <summary>Usage in XAML: <c>{l:Text SomeKey}</c>.</summary>
public sealed class TextExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = TextSource.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
