using Stowage.Core.Age;
using Stowage.Core.Backup;
using Stowage.Core.IO;
using Stowage.Core.Tests.Age;

namespace Stowage.Core.Tests.Backup;

/// <summary>Gives each test its own folders and shortcuts for the usual calls.</summary>
public abstract class BackupTestBase : IDisposable
{
    protected const string Password = "correct horse battery staple";

    protected BackupTestBase()
    {
        Root = Directory.CreateTempSubdirectory("stowage-tests-").FullName;
        Source = Directory.CreateDirectory(Path.Combine(Root, "Source")).FullName;
        OutputFolder = Directory.CreateDirectory(Path.Combine(Root, "output")).FullName;
        Target = Directory.CreateDirectory(Path.Combine(Root, "target")).FullName;
        Output = Path.Combine(OutputFolder, "backup.tar.age");
    }

    protected string Root { get; }

    protected string Source { get; }

    protected string OutputFolder { get; }

    protected string Output { get; }

    protected string Target { get; }

    public void Dispose()
    {
        Directory.Delete(@"\\?\" + Root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private protected static BackupServiceOptions Options { get; } = new() { WorkFactor = AgeTestHelper.FastWorkFactor };

    private protected Task<BackupResult> Create(
        BackupServiceOptions? options = null,
        Func<SourceProblem, bool>? confirmSkip = null,
        Action<BackupProgress>? onProgress = null,
        CancellationToken cancellationToken = default,
        string? source = null) =>
        new BackupService(options ?? Options).CreateAsync(
            source ?? Source,
            Output,
            Password,
            confirmSkip is null ? null : (problem, _) => Task.FromResult(confirmSkip(problem)),
            onProgress is null ? null : new InlineProgress(onProgress),
            cancellationToken);

    private protected Task<RestoreResult> Restore(
        string password = Password,
        BackupServiceOptions? options = null,
        Action<BackupProgress>? onProgress = null,
        CancellationToken cancellationToken = default) =>
        new BackupService(options ?? Options).RestoreAsync(
            Output, Target, password, onProgress is null ? null : new InlineProgress(onProgress), cancellationToken);

    private protected static BackupServiceOptions WithOutput(Func<Stream, Stream> wrap) =>
        Options with { CreateOutput = path => wrap(Options.CreateOutput(path)) };

    private protected static BackupServiceOptions WithVolume(long? available, long? maxFile) =>
        Options with { GetVolume = _ => new VolumeInfo(available, maxFile) };

    protected string WriteSource(string relativePath, byte[] content)
    {
        string path = Path.Combine(Source, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    protected void WriteOutput(Action<Stream> write)
    {
        using var stream = new AgeEncryptStream(File.Create(Output), Password, AgeTestHelper.FastWorkFactor);
        write(stream);
        stream.Complete();
    }

    protected static byte[] Bytes(int length) => AgeTestHelper.RandomBytes(length);

    protected void AssertNoOutput() => Assert.Empty(Directory.EnumerateFileSystemEntries(OutputFolder));

    protected void AssertNothingRestored()
    {
        Assert.Empty(Directory.EnumerateFileSystemEntries(Target));
        Assert.Equal(["Source", "output", "target"], Directory.EnumerateFileSystemEntries(Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    /// <summary>Relative path, kind, time and content of everything in a folder.</summary>
    protected static List<string> Describe(string folder)
    {
        string root = @"\\?\" + folder;
        return
        [
            .. new DirectoryInfo(root)
                .EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
                .Select(item => string.Join('|',
                    Path.GetRelativePath(root, item.FullName),
                    GetLastWriteTime(item).Ticks,
                    item is FileInfo file ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file.FullName))) : "folder"))
                .Order(StringComparer.Ordinal),
        ];
    }

    private static DateTime GetLastWriteTime(FileSystemInfo item)
    {
        // The value from a folder listing can be out of date.
        item.Refresh();
        return item.LastWriteTimeUtc;
    }

    private sealed class InlineProgress(Action<BackupProgress> action) : IProgress<BackupProgress>
    {
        public void Report(BackupProgress value) => action(value);
    }
}
