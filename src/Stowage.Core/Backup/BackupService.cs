using Stowage.Core.Age;
using Stowage.Core.IO;

namespace Stowage.Core.Backup;

/// <summary>Replaces parts of the environment in tests.</summary>
internal sealed record BackupServiceOptions
{
    public int WorkFactor { get; init; } = ScryptRecipient.DefaultWorkFactor;

    public Func<string, VolumeInfo> GetVolume { get; init; } = VolumeInfo.Get;

    public Func<string, bool> IsRedirected { get; init; } = AppDataRedirection.AppliesTo;

    public void CheckRedirection(string directory)
    {
        if (IsRedirected(directory))
        {
            throw new BackupException(BackupError.FolderIsRedirected, "Windows would hide new files in this folder from other programs.", directory);
        }
    }

    /// <summary>Creates the output file and must fail if it already exists.</summary>
    public Func<string, Stream> CreateOutput { get; init; } =
        path => new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
}

public sealed class BackupService : IBackupService
{
    private readonly BackupServiceOptions _options;

    public BackupService()
        : this(new BackupServiceOptions())
    {
    }

    internal BackupService(BackupServiceOptions options) => _options = options;

    public Task<SourceAnalysis> AnalyzeSourceAsync(string sourcePath, CancellationToken cancellationToken) =>
        Task.Run(() => AnalyzeSource(sourcePath, cancellationToken), cancellationToken);

    public Task<OutputAnalysis> AnalyzeOutputAsync(string sourcePath, string outputPath, CancellationToken cancellationToken) =>
        Task.Run(() => AnalyzeOutput(sourcePath, outputPath), cancellationToken);

    public Task<long> GetBackupSizeAsync(string backupPath, CancellationToken cancellationToken) =>
        Task.Run(() => GetBackupSize(backupPath), cancellationToken);

    public Task<BackupResult> CreateAsync(
        string sourcePath,
        string outputPath,
        string password,
        Func<SourceProblem, CancellationToken, Task<bool>>? confirmSkip,
        IProgress<BackupProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return Task.Run(
            () => new BackupCreator(_options, password, confirmSkip, progress, cancellationToken).Create(sourcePath, outputPath),
            cancellationToken);
    }

    public Task<RestoreResult> RestoreAsync(
        string backupPath,
        string targetDirectory,
        string password,
        IProgress<BackupProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return Task.Run(
            () => new BackupRestorer(_options, password, progress, cancellationToken).Restore(backupPath, targetDirectory),
            cancellationToken);
    }

    private static SourceAnalysis AnalyzeSource(string sourcePath, CancellationToken cancellationToken)
    {
        var problems = new List<SourceProblem>();
        SourceScan scan = new SourceScanner(problems.Add, cancellationToken).Scan(sourcePath);
        List<SourceEntry> cloudOnly = [.. scan.Entries.Where(entry => entry.IsCloudOnly)];
        int directories = scan.Entries.Count(entry => entry.IsDirectory);
        return new SourceAnalysis(
            scan.Entries.Count - directories,
            directories,
            scan.ContentBytes,
            SourceScanner.EstimateOutputBytes(scan),
            cloudOnly.Count,
            cloudOnly.Sum(entry => entry.Length),
            problems);
    }

    private OutputAnalysis AnalyzeOutput(string sourcePath, string outputPath)
    {
        string output = Path.GetFullPath(outputPath);
        BackupCreator.CheckOutputPath(sourcePath, output);
        _options.CheckRedirection(Path.GetDirectoryName(output)!);
        VolumeInfo volume = _options.GetVolume(Path.GetDirectoryName(output)!);
        return new OutputAnalysis(volume.AvailableBytes, volume.MaxFileBytes);
    }

    private static long GetBackupSize(string backupPath)
    {
        using FileStream file = BackupRestorer.OpenBackup(Path.GetFullPath(backupPath));
        return file.Length;
    }
}
