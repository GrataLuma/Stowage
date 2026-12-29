using System.IO;
using System.Xml.Linq;
using Stowage.App.Localization;

namespace Stowage.App.Tests;

public class PackageTests
{
    private static readonly string Folder = Path.Combine(LocalizationTests.FindRepository(), "src", "Stowage.Package");
    private static readonly XElement Manifest = XDocument.Load(Path.Combine(Folder, "AppxManifest.xml")).Root!;

    [Fact]
    public void StoreShowsAllLanguagesOfApplication()
    {
        IEnumerable<string> languages = Elements("Resource").Select(resource => resource.Attribute("Language")!.Value);

        Assert.Equal(Languages.Supported.Select(language => language == "en" ? "en-US" : language).Order(), languages.Order());
    }

    [Fact]
    public void EveryImageOfManifestExists()
    {
        string[] images =
        [
            .. Elements("Logo").Select(logo => logo.Value),
            .. Elements("VisualElements").Attributes().Where(attribute => attribute.Name.LocalName.EndsWith("Logo", StringComparison.Ordinal)).Select(attribute => attribute.Value),
        ];

        Assert.Equal(3, images.Length);
        Assert.All(images, image => Assert.True(File.Exists(Path.Combine(Folder, Path.ChangeExtension(image, ".scale-100.png"))), image));
    }

    /// <summary>The Store has to approve each restricted capability, so a new one must be a decision.</summary>
    [Fact]
    public void PackageNeedsOnlyFullTrust() =>
        Assert.Equal(["runFullTrust"], Elements("Capabilities").Elements().Select(capability => capability.Attribute("Name")!.Value));

    private static IEnumerable<XElement> Elements(string name) => Manifest.Descendants().Where(element => element.Name.LocalName == name);
}
