namespace Stowage.Core.Backup;

public enum BackupError
{
    SourceNotFound,

    /// <summary>The selected source is itself a symbolic link or a junction.</summary>
    SourceIsLink,

    SourceUnreadable,
    UnsupportedSourceName,

    /// <summary>A file changed while it was being read. Trying again may help.</summary>
    SourceChanged,

    OutputExists,

    /// <summary>A ".partial" file from an interrupted backup, or from one that is still running, exists.</summary>
    UnfinishedOutputExists,

    OutputInsideSource,

    /// <summary>Windows would hide the new files from other programs, see <see cref="IO.AppDataRedirection"/>.</summary>
    FolderIsRedirected,

    NotEnoughSpace,

    /// <summary>The output would exceed the file size limit of the drive (FAT32).</summary>
    OutputTooLargeForDrive,

    WriteFailed,
    VerificationFailed,
    BackupUnreadable,
    TargetNotFound,

    /// <summary>The file was decrypted, but its content is not a valid tar archive.</summary>
    InvalidArchive,

    /// <summary>The archive contains a link or a path that is dangerous to restore.</summary>
    UnsafeArchive,
}

/// <summary>
/// A backup or a restore failed. A wrong password and a damaged file are reported as
/// <see cref="Age.AgeException"/> instead.
/// </summary>
public sealed class BackupException : Exception
{
    public BackupException(BackupError error, string message, string? path = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
        Path = path;
    }

    public BackupError Error { get; }

    /// <summary>The file or folder that the error is about, if there is one.</summary>
    public string? Path { get; }
}
