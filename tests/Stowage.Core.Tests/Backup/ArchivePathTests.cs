using Stowage.Core.Backup;

namespace Stowage.Core.Tests.Backup;

public class ArchivePathTests
{
    [Theory]
    [InlineData("file.txt")]
    [InlineData(".gitignore")]
    [InlineData("console.log")]
    [InlineData("nullable.cs")]
    [InlineData("COM10")]
    [InlineData("my con.txt")]
    [InlineData("..hidden")]
    [InlineData(" leading space")]
    [InlineData("žluťoučký 🐎 'x' [1] {2} #3 100% a&b;c=d~1")]
    public void SupportsUsualNames(string name) => Assert.True(ArchivePath.IsSupportedName(name));

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a:b")]
    [InlineData("new\nline")]
    [InlineData("nul\0")]
    [InlineData("Aux")]
    [InlineData("con.txt")]
    [InlineData("com1.tar.gz")]
    public void RefusesNamesWithSpecialMeaning(string name) => Assert.False(ArchivePath.IsSupportedName(name));

    [Fact]
    public void RefusesInvalidUnicode()
    {
        // Such a name would come back changed. Not a theory, because the test runner cannot pass these strings.
        Assert.False(ArchivePath.IsSupportedName("a\uD83D"));
        Assert.False(ArchivePath.IsSupportedName("\uDC0Eb"));
    }

    [Fact]
    public void SplitsPaths()
    {
        Assert.Equal(["a", "b.txt"], ArchivePath.TryParse("a/b.txt")!);
        Assert.Equal(["a", "b"], ArchivePath.TryParse("./a/b/")!);
        Assert.Empty(ArchivePath.TryParse("./")!);
        Assert.Null(ArchivePath.TryParse(""));
        Assert.Null(ArchivePath.TryParse("/"));
        Assert.Null(ArchivePath.TryParse("a//"));
    }
}
