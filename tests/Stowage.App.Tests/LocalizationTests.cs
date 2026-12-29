using System.Collections;
using System.Globalization;
using System.IO;
using System.Resources;
using System.Text.RegularExpressions;
using Stowage.App.Localization;
using Stowage.Core.Age;
using Stowage.Core.Backup;

namespace Stowage.App.Tests;

public partial class LocalizationTests
{
    private static readonly Dictionary<string, string> English = Load("en");

    public static TheoryData<string> Translations => [.. Languages.Supported.Where(language => language != "en")];

    [Theory]
    [MemberData(nameof(Translations))]
    public void TranslationIsComplete(string language)
    {
        Dictionary<string, string> texts = Load(language);

        Assert.Equal(English.Keys.Order(), texts.Keys.Order());
        foreach ((string key, string text) in texts)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.True(
                Placeholders(English[key]).SequenceEqual(Placeholders(text)),
                $"{key}: the numbered placeholders are different.");
        }

        Assert.Equal(5, texts["SizeUnits"].Split(' ').Length);

        // File dialogs need the same patterns, only with other descriptions.
        foreach (string filter in (string[])["FilterBackup", "FilterNewBackup"])
        {
            Assert.Equal(English[filter].Split('|').Where((_, index) => index % 2 == 1), texts[filter].Split('|').Where((_, index) => index % 2 == 1));
        }
    }

    [Fact]
    public void EveryErrorHasText()
    {
        Assert.All(Enum.GetNames<AgeError>().Concat(Enum.GetNames<BackupError>()), name => Assert.Contains("Error" + name, English.Keys));
        Assert.All(Enum.GetNames<SourceProblemReason>(), name => Assert.Contains("Reason" + name, English.Keys));
        Assert.All(Enum.GetNames<BackupPhase>(), name => Assert.Contains("Phase" + name, English.Keys));
    }

    [Fact]
    public void WindowsUseOnlyExistingTextsAndNoTextIsUnused()
    {
        string source = Path.Combine(FindRepository(), "src", "Stowage.App");
        string xaml = ReadAll(source, "*.xaml");
        string code = ReadAll(source, "*.cs");

        HashSet<string> used = [.. TextInXaml().Matches(xaml).Select(match => match.Groups[1].Value)];
        used.UnionWith(QuotedName().Matches(code).Select(match => match.Groups[1].Value).Where(English.ContainsKey));

        Assert.Equal([], used.Except(English.Keys));
        Assert.Equal([], English.Keys.Except(used).Where(key => !ComposedKey().IsMatch(key)));
    }

    [Theory]
    [InlineData(null, "cs-CZ", "cs")]
    [InlineData(null, "de-AT", "de")]
    [InlineData(null, "pt-PT", "pt-BR")]
    [InlineData(null, "ja-JP", "en")]
    [InlineData("fr", "cs-CZ", "fr")]
    [InlineData("nonsense", "cs-CZ", "cs")]
    public void ChoosesLanguage(string? selected, string windows, string expected)
    {
        CultureInfo culture = Languages.Resolve(selected, CultureInfo.GetCultureInfo(windows));

        CultureInfo previous = Text.Culture;
        try
        {
            Text.Culture = culture;
            Assert.Equal(Load(expected)["StartBackup"], Text.Get("StartBackup"));
        }
        finally
        {
            Text.Culture = previous;
        }
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1,023 B")]
    [InlineData(1024, "1.00 KB")]
    [InlineData(15_728_640, "15.0 MB")]
    [InlineData(5_368_709_120, "5.00 GB")]
    public void FormatsSizes(long bytes, string expected)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.Equal(expected, Text.Size(bytes));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static Dictionary<string, string> Load(string language)
    {
        var manager = new ResourceManager("Stowage.App.Localization.Strings", typeof(Text).Assembly);
        CultureInfo culture = language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
        ResourceSet set = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"There are no texts for '{language}'.");
        return set.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
    }

    private static IEnumerable<string> Placeholders(string text) => Placeholder().Matches(text).Select(match => match.Value).Order();

    internal static string ReadAll(string folder, string pattern) => string.Join(
        '\n',
        Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories)
            .Where(path => !path.Contains(@"\obj\") && !path.Contains(@"\bin\"))
            .Select(File.ReadAllText));

    internal static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Stowage.slnx")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }

    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\{l:Text (\w+)\}")]
    private static partial Regex TextInXaml();

    [GeneratedRegex("\"(\\w+)\"")]
    private static partial Regex QuotedName();

    [GeneratedRegex("^(Error|Phase|Reason)")]
    private static partial Regex ComposedKey();
}
