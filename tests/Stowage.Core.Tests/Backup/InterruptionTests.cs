using Stowage.Core.Age;
using Stowage.Core.Backup;
using Stowage.Core.IO;

namespace Stowage.Core.Tests.Backup;

/// <summary>Whatever goes wrong, there must be neither a file with the final name nor a leftover.</summary>
public class InterruptionTests : BackupTestBase
{
    private const int DiskFull = unchecked((int)0x80070070);
    private const int DeviceNotConnected = unchecked((int)0x8007048F);

    public InterruptionTests()
    {
        WriteSource("a.bin", Bytes(300_000));
        WriteSource("folder/b.bin", Bytes(300_000));
    }

    [Theory]
    [InlineData(BackupPhase.Encrypting)]
    [InlineData(BackupPhase.Verifying)]
    public async Task CancelledBackupLeavesNothing(BackupPhase phase)
    {
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Create(
            onProgress: report => CancelIn(phase, report, cancellation),
            cancellationToken: cancellation.Token));

        AssertNoOutput();
    }

    [Theory]
    [InlineData(DiskFull, BackupError.NotEnoughSpace)]
    [InlineData(DeviceNotConnected, BackupError.WriteFailed)]
    public async Task FailedWriteLeavesNothing(int errorCode, BackupError expected)
    {
        BackupServiceOptions options = WithOutput(output => new TestStream(output)
        {
            BeforeWrite = (written, _) =>
            {
                if (written > 200_000)
                {
                    throw new IOException("Simulated failure.", errorCode);
                }
            },
        });

        var exception = await Assert.ThrowsAsync<BackupException>(() => Create(options, confirmSkip: _ => true));

        Assert.Equal(expected, exception.Error);
        AssertNoOutput();
    }

    [Theory]
    [InlineData(10)]
    [InlineData(300)]
    [InlineData(400_000)]
    public async Task VerificationFindsDamageMadeByDrive(int position)
    {
        BackupServiceOptions options = WithOutput(output => new TestStream(output)
        {
            BeforeWrite = (written, data) =>
            {
                if (position >= written && position < written + data.Length)
                {
                    data[position - written] ^= 0x04;
                }
            },
        });

        var exception = await Assert.ThrowsAsync<BackupException>(() => Create(options));

        Assert.Equal(BackupError.VerificationFailed, exception.Error);
        AssertNoOutput();
    }

    [Theory]
    [InlineData("backup.tar.age", BackupError.OutputExists)]
    [InlineData("backup.tar.age.partial", BackupError.UnfinishedOutputExists)]
    public async Task ExistingFileIsNotTouched(string name, BackupError expected)
    {
        string existing = Path.Combine(OutputFolder, name);
        File.WriteAllText(existing, "previous");

        var exception = await Assert.ThrowsAsync<BackupException>(() => Create());

        Assert.Equal((expected, existing), (exception.Error, exception.Path));
        Assert.Equal("previous", File.ReadAllText(Assert.Single(Directory.EnumerateFiles(OutputFolder))));
    }

    [Fact]
    public async Task OutputInsideSourceIsRefused()
    {
        foreach (string output in (string[])[Path.Combine(Source, "x.age"), Path.Combine(Source.ToUpperInvariant(), "folder", "x.age")])
        {
            var exception = await Assert.ThrowsAsync<BackupException>(
                () => new BackupService(Options).CreateAsync(Source, output, Password, null, null, default));
            Assert.Equal(BackupError.OutputInsideSource, exception.Error);
        }

        // A sibling whose name starts the same is fine.
        await new BackupService(Options).CreateAsync(Source, Source + ".age", Password, null, null, default);
        File.Delete(Source + ".age");
    }

    /// <summary>In an application installed from the Store, Windows would hide the files and delete them later.</summary>
    [Fact]
    public async Task RedirectedFolderIsRefused()
    {
        WriteSource("file.txt", Bytes(10));
        BackupServiceOptions options = Options with { IsRedirected = folder => folder == OutputFolder || folder == Target };
        var service = new BackupService(options);

        await AssertRefused(() => service.AnalyzeOutputAsync(Source, Output, default), OutputFolder);
        await AssertRefused(() => Create(options), OutputFolder);
        AssertNoOutput();

        await Create();
        await AssertRefused(() => Restore(options: options), Target);
        AssertNothingRestored();

        static async Task AssertRefused(Func<Task> operation, string folder)
        {
            var exception = await Assert.ThrowsAsync<BackupException>(operation);
            Assert.Equal((BackupError.FolderIsRedirected, folder), (exception.Error, exception.Path));
        }
    }

    [Fact]
    public void OnlyAppDataIsRedirectedAndOnlyInPackage()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local = Path.Combine(profile, "AppData", "Local");

        Assert.All([local, local.ToUpperInvariant() + @"\x\", @"\\?\" + local, Path.Combine(profile, "AppData")], path => Assert.True(AppDataRedirection.IsInAppData(path), path));
        Assert.All([profile, Path.Combine(profile, "AppData backup"), Path.Combine(profile, "Dropbox"), @"\\server\AppData"], path => Assert.False(AppDataRedirection.IsInAppData(path), path));

        // The tests do not run from a package.
        Assert.False(AppDataRedirection.AppliesTo(local));
    }

    [Theory]
    [InlineData(100_000L, null, BackupError.NotEnoughSpace)]
    [InlineData(null, 100_000L, BackupError.OutputTooLargeForDrive)]
    public async Task UnsuitableDriveIsRefusedInAdvance(long? available, long? maxFile, BackupError expected)
    {
        BackupServiceOptions options = WithVolume(available, maxFile) with
        {
            CreateOutput = _ => throw new InvalidOperationException("Nothing should be written."),
        };

        var exception = await Assert.ThrowsAsync<BackupException>(() => Create(options));

        Assert.Equal(expected, exception.Error);
    }

    [Fact]
    public async Task CancelledRestoreLeavesNothing()
    {
        await Create();
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Restore(
            onProgress: report => CancelIn(BackupPhase.Restoring, report, cancellation),
            cancellationToken: cancellation.Token));

        AssertNothingRestored();
    }

    [Fact]
    public async Task DamagedOrTruncatedBackupRestoresNothing()
    {
        await Create();
        byte[] backup = File.ReadAllBytes(Output);

        byte[] damaged = [.. backup];
        damaged[^20] ^= 1;
        File.WriteAllBytes(Output, damaged);
        var exception = await Assert.ThrowsAsync<AgeException>(() => Restore());
        Assert.Equal(AgeError.PayloadCorrupted, exception.Error);
        AssertNothingRestored();

        File.WriteAllBytes(Output, backup[..400_000]);
        await Assert.ThrowsAsync<AgeException>(() => Restore());
        AssertNothingRestored();
    }

    [Fact]
    public async Task WrongPasswordRestoresNothing()
    {
        await Create();

        var exception = await Assert.ThrowsAsync<AgeException>(() => Restore("wrong password"));

        Assert.Equal(AgeError.WrongPassphraseOrDamagedHeader, exception.Error);
        AssertNothingRestored();
    }

    [Fact]
    public async Task RestoreChecksFreeSpaceFirst()
    {
        await Create();

        var exception = await Assert.ThrowsAsync<BackupException>(() => Restore(options: WithVolume(1000, null)));

        Assert.Equal(BackupError.NotEnoughSpace, exception.Error);
        AssertNothingRestored();
    }

    private static void CancelIn(BackupPhase phase, BackupProgress report, CancellationTokenSource cancellation)
    {
        if (report.Phase == phase)
        {
            cancellation.Cancel();
        }
    }
}
