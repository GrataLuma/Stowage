using Stowage.Core.Age;

namespace Stowage.Core.Backup;

public interface IBackupService
{
    /// <summary>Counts what a backup would contain.</summary>
    /// <exception cref="BackupException">The source cannot be backed up.</exception>
    Task<SourceAnalysis> AnalyzeSourceAsync(string sourcePath, CancellationToken cancellationToken);

    /// <summary>Examines the place for the backup without writing anything.</summary>
    /// <exception cref="BackupException">A backup of this source cannot be stored there.</exception>
    Task<OutputAnalysis> AnalyzeOutputAsync(string sourcePath, string outputPath, CancellationToken cancellationToken);

    /// <summary>Gets the size of a backup file. Everything else is encrypted.</summary>
    /// <exception cref="BackupException">The file cannot be read.</exception>
    Task<long> GetBackupSizeAsync(string backupPath, CancellationToken cancellationToken);

    /// <summary>
    /// Creates an encrypted backup of a file or a folder and verifies it. The output file appears under its final
    /// name only after the verification succeeds.
    /// </summary>
    /// <param name="confirmSkip">
    /// Decides about an item that cannot be backed up: true leaves it out, false cancels the backup. Called on
    /// a background thread. Without it, such an item makes the backup fail. Links are left out without asking.
    /// </param>
    /// <exception cref="BackupException">The backup failed. No output file was created.</exception>
    Task<BackupResult> CreateAsync(
        string sourcePath,
        string outputPath,
        string password,
        Func<SourceProblem, CancellationToken, Task<bool>>? confirmSkip,
        IProgress<BackupProgress>? progress,
        CancellationToken cancellationToken);

    /// <summary>Restores a backup into a new folder inside the target folder. Never overwrites existing files.</summary>
    /// <exception cref="AgeException">The password is wrong or the file is damaged.</exception>
    /// <exception cref="BackupException">The restore failed. Nothing was left in the target folder.</exception>
    Task<RestoreResult> RestoreAsync(
        string backupPath,
        string targetDirectory,
        string password,
        IProgress<BackupProgress>? progress,
        CancellationToken cancellationToken);
}
