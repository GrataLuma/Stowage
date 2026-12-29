using Stowage.Core.Backup;

namespace Stowage.Core.Tests.Backup;

public class RoundTripTests : BackupTestBase
{
    [Fact]
    public async Task PreservesNamesTimesStructureAndContent()
    {
        WriteSource("prázdný soubor.txt", []);
        WriteSource("Příliš žluťoučký kůň/úpěl ďábelské ódy.txt", Bytes(100));
        WriteSource("emoji 🐎👩‍👩‍👧/📷.jpg", Bytes(70_000));
        WriteSource("decomposed e\u0301.txt", Bytes(5));
        WriteSource("composed \u00e9.txt", Bytes(6));
        WriteSource("many.dots.in.name.tar.gz", Bytes(513));
        WriteSource("exact block.bin", Bytes(512));
        Directory.CreateDirectory(Path.Combine(Source, "empty folder", "another empty folder"));
        File.SetAttributes(WriteSource("hidden.txt", Bytes(10)), FileAttributes.Hidden | FileAttributes.System);
        File.SetAttributes(WriteSource("read only.txt", Bytes(10)), FileAttributes.ReadOnly);
        File.SetLastWriteTimeUtc(WriteSource("old.txt", Bytes(1)), new DateTime(1999, 12, 31, 23, 59, 58, 123, DateTimeKind.Utc).AddTicks(4567));
        Directory.SetLastWriteTimeUtc(Path.Combine(Source, "empty folder"), new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        List<string> expected = Describe(Source);

        BackupResult backup = await Create();
        RestoreResult restored = await Restore();

        Assert.True(backup.IsComplete);
        Assert.Equal(new FileInfo(Output).Length, backup.OutputBytes);
        Assert.Equal(Path.Combine(Target, "backup"), restored.RestoredPath);
        Assert.Equal(expected, Describe(Path.Combine(restored.RestoredPath, "Source")));
        Assert.Equal((backup.FileCount, backup.DirectoryCount, backup.ContentBytes), (restored.FileCount, restored.DirectoryCount, restored.ContentBytes));
        File.SetAttributes(Path.Combine(Source, "read only.txt"), FileAttributes.Normal);
    }

    [Fact]
    public async Task PreservesPathsLongerThan260Characters()
    {
        string folder = string.Join('/', Enumerable.Repeat("a rather long folder name with diacritics řžý", 8));
        WriteSource(folder + "/file.txt", Bytes(1000));
        Assert.True(Path.Combine(Source, folder).Length > 300);
        List<string> expected = Describe(Source);

        await Create();
        RestoreResult restored = await Restore();

        Assert.Equal(expected, Describe(Path.Combine(restored.RestoredPath, "Source")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65535)]
    [InlineData(65536)]
    [InlineData(1_000_000)]
    public async Task BacksUpSingleFile(int length)
    {
        string file = WriteSource("jeden soubor.bin", Bytes(length));

        BackupResult backup = await Create(source: file);
        RestoreResult restored = await Restore();

        Assert.Equal((1, 0), (backup.FileCount, backup.DirectoryCount));
        Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(restored.RestoredPath, "jeden soubor.bin")));
    }

    [Fact]
    public async Task BacksUpEmptyFolder()
    {
        BackupResult backup = await Create();
        RestoreResult restored = await Restore();

        Assert.Equal((0, 1), (backup.FileCount, backup.DirectoryCount));
        Assert.True(Directory.Exists(Path.Combine(restored.RestoredPath, "Source")));
    }

    [Fact]
    public async Task TimesBefore1970AreMovedTo1970()
    {
        File.SetLastWriteTimeUtc(WriteSource("ancient.txt", Bytes(1)), new DateTime(1950, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        await Create();
        RestoreResult restored = await Restore();

        Assert.Equal(DateTime.UnixEpoch, File.GetLastWriteTimeUtc(Path.Combine(restored.RestoredPath, "Source", "ancient.txt")));
    }

    [Fact]
    public async Task RestoreChoosesNewNameInsteadOfOverwriting()
    {
        WriteSource("file.txt", Bytes(10));
        Directory.CreateDirectory(Path.Combine(Target, "backup"));
        File.WriteAllText(Path.Combine(Target, "backup (2)"), "a file, not a folder");
        await Create();

        RestoreResult restored = await Restore();

        Assert.Equal(Path.Combine(Target, "backup (3)"), restored.RestoredPath);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(Target, "backup")));
        Assert.Equal("a file, not a folder", File.ReadAllText(Path.Combine(Target, "backup (2)")));
    }

    [Theory]
    [InlineData(@"C:\x\backup-2026-12-29-1000.tar.age", "backup-2026-12-29-1000")]
    [InlineData(@"C:\x\Backup.TAR.AGE", "Backup")]
    [InlineData(@"C:\x\photos.age", "photos")]
    [InlineData(@"C:\x\no extension", "no extension")]
    [InlineData(@"C:\x\.tar.age", "restored")]
    [InlineData(@"C:\x\name .tar.age", "name")]
    [InlineData(@"C:\x\nul.tar.age", "restored")]
    public void FolderNameComesFromBackupName(string path, string expected) =>
        Assert.Equal(expected, BackupRestorer.GetFolderName(path));

    [Fact]
    public async Task DataDoNotPileUpInMemoryOfWindows()
    {
        WriteSource("large.bin", Bytes(40_000_000));
        var savedAt = new List<long>();
        BackupServiceOptions options = Options with { CreateOutput = path => new FlushRecorder(path, savedAt) };

        BackupResult backup = await Create(options);

        Assert.Equal(backup.OutputBytes, savedAt[^1]);
        Assert.All(savedAt.Prepend(0).Zip(savedAt), step => Assert.InRange(step.Second - step.First, 0, 17 * 1024 * 1024));
    }

    [Fact]
    public async Task ProgressCoversBothPhases()
    {
        WriteSource("a.bin", Bytes(300_000));
        WriteSource("b.bin", Bytes(300_000));
        var reports = new List<BackupProgress>();

        await Create(onProgress: reports.Add);
        await Restore(onProgress: reports.Add);

        Assert.Equal([BackupPhase.Encrypting, BackupPhase.Verifying, BackupPhase.Restoring], reports.Select(report => report.Phase).Distinct());
        foreach (IGrouping<BackupPhase, BackupProgress> phase in reports.GroupBy(report => report.Phase))
        {
            Assert.Equal(0, phase.First().BytesProcessed);
            Assert.Equal(phase.Last().BytesTotal, phase.Last().BytesProcessed);
            Assert.Equal(phase.Select(report => report.BytesProcessed).Order(), phase.Select(report => report.BytesProcessed));
        }
    }

    [Fact]
    public async Task EstimateIsCloseToRealSizeAndNeverLower()
    {
        for (int number = 0; number < 200; number++)
        {
            WriteSource($"folder {number % 7}/{new string('ž', number)}.bin", Bytes(number * 50));
        }

        var service = new BackupService(Options);
        SourceAnalysis analysis = await service.AnalyzeSourceAsync(Source, default);
        OutputAnalysis output = await service.AnalyzeOutputAsync(Source, Output, default);
        BackupResult backup = await Create();

        Assert.Equal((backup.FileCount, backup.DirectoryCount, backup.ContentBytes), (analysis.FileCount, analysis.DirectoryCount, analysis.ContentBytes));
        Assert.InRange(analysis.EstimatedOutputBytes, backup.OutputBytes, backup.OutputBytes * 1.05);
        Assert.True(output.HasSpaceFor(analysis.EstimatedOutputBytes) && output.AllowsFileOf(analysis.EstimatedOutputBytes));
        Assert.True(output.AvailableBytes > 0);
        Assert.Equal(backup.OutputBytes, await service.GetBackupSizeAsync(Output, default));
    }

    [Fact]
    public async Task AnalysisRefusesUnusablePaths()
    {
        var service = new BackupService(Options);
        string missing = Path.Combine(Root, "missing");
        File.WriteAllText(Output, "previous");

        Assert.Equal(BackupError.SourceNotFound, await GetError(service.AnalyzeSourceAsync(missing, default)));
        Assert.Equal(BackupError.OutputExists, await GetError(service.AnalyzeOutputAsync(Source, Output, default)));
        Assert.Equal(BackupError.OutputInsideSource, await GetError(service.AnalyzeOutputAsync(Source, Path.Combine(Source, "x.age"), default)));
        Assert.Equal(BackupError.BackupUnreadable, await GetError(service.GetBackupSizeAsync(missing, default)));
        Assert.Equal(BackupError.BackupUnreadable, await GetError(service.GetBackupSizeAsync(Source, default)));

        static async Task<BackupError> GetError(Task task) => (await Assert.ThrowsAsync<BackupException>(() => task)).Error;
    }

    private sealed class FlushRecorder(string path, List<long> savedAt) : FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
    {
        public override void Flush(bool flushToDisk)
        {
            base.Flush(flushToDisk);
            if (flushToDisk)
            {
                savedAt.Add(Position);
            }
        }
    }
}
