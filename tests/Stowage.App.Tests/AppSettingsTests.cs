using System.IO;
using Stowage.App.Infrastructure;

namespace Stowage.App.Tests;

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "stowage-app-tests-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_folder, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void LanguageIsRemembered()
    {
        Assert.Null(new AppSettings(SettingsPath).Language);

        new AppSettings(SettingsPath).Language = "de";
        Assert.Equal("de", new AppSettings(SettingsPath).Language);

        new AppSettings(SettingsPath).Language = null;
        Assert.Null(new AppSettings(SettingsPath).Language);
    }

    [Theory]
    [InlineData("""{"PasswordLossAcknowledged":true,"Language":"cs"}""", "cs")]
    [InlineData("{ damaged", null)]
    [InlineData("", null)]
    public void OlderOrDamagedFileIsNoProblem(string content, string? expected)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsPath, content);

        Assert.Equal(expected, new AppSettings(SettingsPath).Language);
    }
}
