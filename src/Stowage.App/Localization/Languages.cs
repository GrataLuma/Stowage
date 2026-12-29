using System.Globalization;
using Stowage.App.Infrastructure;

namespace Stowage.App.Localization;

/// <param name="culture">Culture name, or null for the language of Windows.</param>
public sealed class Language(string? culture) : ObservableObject
{
    public string? Culture => culture;

    /// <summary>The name in the language itself.</summary>
    public string Name => culture is null ? Text.Get("LanguageOfWindows") : Languages.GetNativeName(culture);

    public void RefreshName() => OnPropertyChanged(nameof(Name));

    /// <summary>Screen readers use this.</summary>
    public override string ToString() => Name;
}

public static class Languages
{
    /// <summary>English is the default. Each other language has its own Strings.*.resx file.</summary>
    public static IReadOnlyList<string> Supported { get; } = ["en", "cs", "de", "es", "fr", "it", "pl", "pt-BR", "sk"];

    /// <summary>Languages by their own names, after the option to follow Windows.</summary>
    public static IReadOnlyList<Language> Choices =>
    [
        new Language(null),
        .. Supported.Select(name => new Language(name)).OrderBy(language => language.Name, StringComparer.InvariantCulture),
    ];

    /// <summary>The culture to use for texts. Resources fall back to English for any other language of Windows.</summary>
    public static CultureInfo Resolve(string? selected, CultureInfo windowsLanguage)
    {
        if (selected is not null && Supported.Contains(selected))
        {
            return CultureInfo.GetCultureInfo(selected);
        }

        // Portuguese from Portugal is closer to our Brazilian texts than English is.
        return windowsLanguage.TwoLetterISOLanguageName == "pt" ? CultureInfo.GetCultureInfo("pt-BR") : windowsLanguage;
    }

    internal static string GetNativeName(string culture)
    {
        CultureInfo info = CultureInfo.GetCultureInfo(culture);
        return info.TextInfo.ToUpper(info.NativeName[0]) + info.NativeName[1..];
    }
}
