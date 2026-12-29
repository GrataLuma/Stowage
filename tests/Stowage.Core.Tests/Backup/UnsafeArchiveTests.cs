using System.Formats.Tar;
using System.Text;
using Stowage.Core.Backup;

namespace Stowage.Core.Tests.Backup;

public class UnsafeArchiveTests : BackupTestBase
{
    public static TheoryData<string> UnsafePaths =>
    [
        "../evil.txt", "folder/../../evil.txt", "folder/..", "..", "/evil.txt", "//server/share/evil.txt",
        @"..\evil.txt", @"folder\evil.txt", @"\evil.txt", "C:/evil.txt", @"C:\evil.txt", "C:evil.txt",
        "file.txt:stream", "CON", "nul", "folder/NUL.txt", "aux.tar.gz", "com1", "LPT9.log", "COM¹", "nul .txt", "CONIN$",
        "trailing./x", "trailing /x", "x.", "x ", ".. /evil.txt", ".../evil.txt", "a//b", "folder/./x",
        "que?stion", "aster*isk", "pi|pe", "quo\"te", "less<", "tab\t", "bell\a",
    ];

    [Theory]
    [MemberData(nameof(UnsafePaths))]
    public async Task UnsafePathRestoresNothing(string path)
    {
        WriteArchive(
            File_("good.txt"),
            File_(path));

        var exception = await Assert.ThrowsAsync<BackupException>(() => Restore());

        Assert.Equal(BackupError.UnsafeArchive, exception.Error);
        AssertNothingRestored();
    }

    [Theory]
    [InlineData(TarEntryType.SymbolicLink)]
    [InlineData(TarEntryType.HardLink)]
    public async Task LinkRestoresNothing(TarEntryType type)
    {
        WriteArchive(
            File_("good.txt"),
            new PaxTarEntry(type, "link") { LinkName = type == TarEntryType.HardLink ? "good.txt" : @"C:\Windows" },
            File_("link/evil.txt"));

        var exception = await Assert.ThrowsAsync<BackupException>(() => Restore());

        Assert.Equal((BackupError.UnsafeArchive, "link"), (exception.Error, exception.Path));
        AssertNothingRestored();
    }

    [Theory]
    [InlineData("a.txt", "a.txt")]
    [InlineData("a.txt", "A.TXT")]
    [InlineData("a", "a/b")]
    [InlineData("a/b", "a")]
    public async Task ConflictingPathsRestoreNothing(string first, string second)
    {
        WriteArchive(File_(first), File_(second));

        var exception = await Assert.ThrowsAsync<BackupException>(() => Restore());

        Assert.Equal(BackupError.UnsafeArchive, exception.Error);
        AssertNothingRestored();
    }

    [Fact]
    public async Task AcceptsPathsStartingWithDot()
    {
        WriteArchive(
            new PaxTarEntry(TarEntryType.Directory, "./"),
            File_("./folder/file.txt"),
            File_(".hidden"));

        RestoreResult restored = await Restore();

        Assert.True(File.Exists(Path.Combine(restored.RestoredPath, "folder", "file.txt")));
        Assert.True(File.Exists(Path.Combine(restored.RestoredPath, ".hidden")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(5000)]
    public async Task ContentThatIsNotTarIsReported(int length)
    {
        WriteOutput(stream => stream.Write(Encoding.ASCII.GetBytes(new string('x', length))));

        var exception = await Assert.ThrowsAsync<BackupException>(() => Restore());

        Assert.Equal(BackupError.InvalidArchive, exception.Error);
        AssertNothingRestored();
    }

    [Fact]
    public async Task ArchiveEndingInsideFileIsReported()
    {
        using var tar = new MemoryStream();
        using (var writer = new TarWriter(tar, TarEntryFormat.Pax, leaveOpen: true))
        {
            writer.WriteEntry(File_("file.bin", 10_000));
        }

        WriteOutput(stream => stream.Write(tar.ToArray().AsSpan(0, 5000)));

        var exception = await Assert.ThrowsAsync<BackupException>(() => Restore());

        Assert.Equal(BackupError.InvalidArchive, exception.Error);
        AssertNothingRestored();
    }

    private static PaxTarEntry File_(string path, int length = 10) =>
        new(TarEntryType.RegularFile, path) { DataStream = new MemoryStream(Bytes(length)) };

    private void WriteArchive(params PaxTarEntry[] entries) => WriteOutput(stream =>
    {
        using var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true);
        foreach (PaxTarEntry entry in entries)
        {
            writer.WriteEntry(entry);
        }
    });
}
