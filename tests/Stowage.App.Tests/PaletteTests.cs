using System.IO;
using System.Text.RegularExpressions;

namespace Stowage.App.Tests;

public partial class PaletteTests
{
    private static readonly string Application = Path.Combine(LocalizationTests.FindRepository(), "src", "Stowage.App");

    /// <summary>A missing color would show only in one theme, and only as a black text or as nothing.</summary>
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HighContrast")]
    public void PaletteDefinesExactlyTheUsedColors(string palette)
    {
        IEnumerable<string> defined = Key().Matches(File.ReadAllText(Path.Combine(Application, "Themes", palette + ".xaml"))).Select(match => match.Groups[1].Value);
        IEnumerable<string> used = DynamicResource().Matches(LocalizationTests.ReadAll(Application, "*.xaml")).Select(match => match.Groups[1].Value);

        Assert.Equal(used.Distinct().Order(), defined.Order());
    }

    [GeneratedRegex("x:Key=\"(\\w+)\"")]
    private static partial Regex Key();

    [GeneratedRegex(@"\{DynamicResource (\w+)\}")]
    private static partial Regex DynamicResource();
}
