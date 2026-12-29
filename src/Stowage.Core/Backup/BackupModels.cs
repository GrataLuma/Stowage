namespace Stowage.Core.Backup;

public enum BackupPhase
{
    Encrypting,
    Verifying,
    Restoring,
}

/// <param name="BytesProcessed">Always relative to <paramref name="BytesTotal"/> of the same phase.</param>
/// <param name="CurrentItem">Path of the file being processed, if known.</param>
public sealed record BackupProgress(BackupPhase Phase, long BytesProcessed, long BytesTotal, string? CurrentItem);

public enum SourceProblemReason
{
    /// <summary>A symbolic link or a junction. These are never followed.</summary>
    Link,

    /// <summary>The item is locked, access is denied, or reading it failed.</summary>
    Unreadable,

    /// <summary>Restoring an item with this name would not be possible or safe.</summary>
    UnsupportedName,
}

/// <summary>An item of the source that cannot be a part of the backup.</summary>
public sealed record SourceProblem(string Path, SourceProblemReason Reason, string Message);

/// <summary>What a backup would contain, so that the user can be warned before it starts.</summary>
/// <param name="CloudOnlyFileCount">Files that will be downloaded, because they are not stored on this computer.</param>
/// <param name="Problems">Items that would be left out.</param>
public sealed record SourceAnalysis(
    int FileCount,
    int DirectoryCount,
    long ContentBytes,
    long EstimatedOutputBytes,
    int CloudOnlyFileCount,
    long CloudOnlyBytes,
    IReadOnlyList<SourceProblem> Problems);

/// <summary>What the output drive allows.</summary>
/// <param name="AvailableBytes">Free space, or null if it cannot be determined.</param>
/// <param name="MaxFileBytes">The file size limit of the drive (FAT32), or null if it does not matter.</param>
public sealed record OutputAnalysis(long? AvailableBytes, long? MaxFileBytes)
{
    public bool HasSpaceFor(long bytes) => AvailableBytes is null || bytes <= AvailableBytes;

    public bool AllowsFileOf(long bytes) => MaxFileBytes is null || bytes <= MaxFileBytes;
}

/// <param name="Skipped">Items that are not in the backup.</param>
public sealed record BackupResult(
    string OutputPath,
    long OutputBytes,
    int FileCount,
    int DirectoryCount,
    long ContentBytes,
    IReadOnlyList<SourceProblem> Skipped)
{
    /// <summary>False if anything was left out. Such a backup must not be presented as complete.</summary>
    public bool IsComplete => Skipped.Count == 0;
}

/// <param name="RestoredPath">The new folder with the restored content.</param>
public sealed record RestoreResult(string RestoredPath, int FileCount, int DirectoryCount, long ContentBytes);
