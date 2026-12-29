using System.Diagnostics;
using System.Runtime.Versioning;
using Stowage.Core.Backup;

namespace Stowage.Core.Tests.Backup;

[SupportedOSPlatform("windows")]
public class SourceProblemTests : BackupTestBase
{
    [Fact]
    public async Task LockedFileFailsBackupWhenNobodyCanDecide()
    {
        using FileStream locked = Lock(WriteSource("locked.txt", Bytes(10)));

        var exception = await Assert.ThrowsAsync<BackupException>(() => Create());

        Assert.Equal(BackupError.SourceUnreadable, exception.Error);
        Assert.Equal(locked.Name, exception.Path);
        AssertNoOutput();
    }

    [Fact]
    public async Task LockedFileCanBeSkippedAndIsReported()
    {
        WriteSource("a.txt", Bytes(10));
        using FileStream locked = Lock(WriteSource("locked.txt", Bytes(10)));
        WriteSource("z.txt", Bytes(10));

        BackupResult backup = await Create(confirmSkip: _ => true);
        RestoreResult restored = await Restore();

        Assert.False(backup.IsComplete);
        SourceProblem skipped = Assert.Single(backup.Skipped);
        Assert.Equal((locked.Name, SourceProblemReason.Unreadable), (skipped.Path, skipped.Reason));
        Assert.Equal(["a.txt", "z.txt"], RestoredNames(restored));
    }

    [Fact]
    public async Task RefusingToSkipCancelsBackup()
    {
        using FileStream locked = Lock(WriteSource("locked.txt", Bytes(10)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Create(confirmSkip: _ => false));

        AssertNoOutput();
    }

    [Fact]
    public async Task FileOpenForWritingCountsAsLocked()
    {
        string path = WriteSource("log.txt", Bytes(10));
        using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

        BackupResult backup = await Create(confirmSkip: _ => true);

        Assert.Equal(path, Assert.Single(backup.Skipped).Path);
    }

    [Fact]
    public async Task FileFailingInTheMiddleIsLeftOutCompletely()
    {
        WriteSource("a.bin", Bytes(200_000));
        string path = WriteSource("b.bin", Bytes(500_000));
        WriteSource("c.bin", Bytes(200_000));
        using var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        holder.Lock(400_000, 10);
        int questions = 0;

        BackupResult backup = await Create(confirmSkip: _ => ++questions == 1);
        RestoreResult restored = await Restore();

        Assert.Equal(1, questions);
        Assert.Equal(path, Assert.Single(backup.Skipped).Path);
        Assert.Equal((2, 400_000), (backup.FileCount, backup.ContentBytes));
        Assert.Equal(["a.bin", "c.bin"], RestoredNames(restored));
    }

    [Fact]
    public async Task JunctionIsNotFollowedAndIsReported()
    {
        string outside = Directory.CreateDirectory(Path.Combine(Root, "output", "outside")).FullName;
        File.WriteAllBytes(Path.Combine(outside, "secret.txt"), Bytes(10));
        string junction = Path.Combine(Source, "junction");
        using (Process process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", junction, outside]) { RedirectStandardOutput = true })!)
        {
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }

        BackupResult backup = await Create();

        Assert.Equal((0, 1), (backup.FileCount, backup.DirectoryCount));
        SourceProblem skipped = Assert.Single(backup.Skipped);
        Assert.Equal((junction, SourceProblemReason.Link), (skipped.Path, skipped.Reason));
        Assert.False(backup.IsComplete);

        var exception = await Assert.ThrowsAsync<BackupException>(
            () => new BackupService(Options).CreateAsync(junction, Path.Combine(OutputFolder, "other.age"), Password, null, null, default));
        Assert.Equal(BackupError.SourceIsLink, exception.Error);
        Directory.Delete(junction);
    }

    [Theory]
    [InlineData("aux.h")]
    [InlineData("trailing dot.")]
    [InlineData("trailing space ")]
    public async Task FileThatCouldNotBeRestoredIsReported(string name)
    {
        WriteSource("trailing dot", Bytes(3));
        WriteSource("trailing space", Bytes(3));
        string path = Path.Combine(Source, name);
        File.WriteAllBytes(@"\\?\" + path, Bytes(10));

        BackupResult backup = await Create(confirmSkip: _ => true);
        RestoreResult restored = await Restore();

        SourceProblem skipped = Assert.Single(backup.Skipped);
        Assert.Equal((path, SourceProblemReason.UnsupportedName), (skipped.Path, skipped.Reason));
        Assert.Equal(["trailing dot", "trailing space"], RestoredNames(restored));
    }

    [Fact]
    public void ChangeDuringReadingIsDetected()
    {
        string path = WriteSource("file.bin", Bytes(100_000));
        var info = new FileInfo(path);
        var entry = new SourceEntry(path, "file.bin", false, info.Length, info.LastWriteTimeUtc, false);
        using SourceFileStream stream = SourceFileStream.Open(entry, _ => { }, default);
        stream.CopyTo(Stream.Null);
        stream.ThrowIfChanged();

        File.SetLastWriteTimeUtc(path, info.LastWriteTimeUtc.AddSeconds(1));

        var exception = Assert.Throws<BackupException>(stream.ThrowIfChanged);
        Assert.Equal((BackupError.SourceChanged, path), (exception.Error, exception.Path));
    }

    [Fact]
    public async Task ChangedFileFailsBackup()
    {
        string path = WriteSource("file.bin", Bytes(3_000_000));

        // The output is written while the source file is open.
        BackupServiceOptions options = WithOutput(output => new TestStream(output)
        {
            BeforeWrite = (written, _) =>
            {
                if (written > 1_000_000)
                {
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(1));
                }
            },
        });

        var exception = await Assert.ThrowsAsync<BackupException>(() => Create(options, confirmSkip: _ => true));

        Assert.Equal((BackupError.SourceChanged, path), (exception.Error, exception.Path));
        AssertNoOutput();
    }

    [Fact]
    public async Task MissingSourceIsReported()
    {
        var exception = await Assert.ThrowsAsync<BackupException>(() => Create(source: Path.Combine(Root, "missing")));

        Assert.Equal(BackupError.SourceNotFound, exception.Error);
    }

    private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.None);

    private static IEnumerable<string?> RestoredNames(RestoreResult restored) =>
        Directory.EnumerateFileSystemEntries(Path.Combine(restored.RestoredPath, "Source")).Select(Path.GetFileName).Order(StringComparer.Ordinal);
}
