using System.Formats.Tar;
using System.Security.Cryptography;
using Stowage.Core.Age;
using Stowage.Core.IO;

namespace Stowage.Core.Backup;

/// <summary>Restores one backup. Treats everything in the archive as untrusted.</summary>
internal sealed class BackupRestorer(
    BackupServiceOptions options,
    string password,
    IProgress<BackupProgress>? progress,
    CancellationToken cancellationToken)
{
    private const string FallbackName = "restored";

    private readonly List<(string Path, DateTime LastWriteTimeUtc)> _directories = [];
    private int _fileCount;
    private long _contentBytes;

    public RestoreResult Restore(string backupPath, string targetDirectory)
    {
        string backup = Path.GetFullPath(backupPath);
        string target = Path.GetFullPath(targetDirectory);
        if (!Directory.Exists(target))
        {
            throw new BackupException(BackupError.TargetNotFound, "The target folder does not exist.", target);
        }

        options.CheckRedirection(target);
        using FileStream file = OpenBackup(backup);
        var reporter = new ProgressReporter(progress, BackupPhase.Restoring, file.Length);
        var source = new MonitoredStream(file, cancellationToken, onBytes: reporter.Add)
        {
            WrapReadError = exception => BackupUnreadable(backup, exception),
        };

        // Fails on a wrong password before anything is created.
        using var decrypted = new AgeDecryptStream(source, password);
        if (file.Length > options.GetVolume(target).AvailableBytes)
        {
            throw new BackupException(BackupError.NotEnoughSpace, "There is not enough free space for the restored files.", target);
        }

        // Inside the target folder, so that the final rename stays on the same drive.
        string temporary = Path.Combine(target, $".stowage-restore-{RandomNumberGenerator.GetHexString(12, lowercase: true)}");
        try
        {
            Directory.CreateDirectory(temporary);
            Extract(decrypted, temporary, reporter);
            cancellationToken.ThrowIfCancellationRequested();
            string restored = MoveToFinalName(temporary, target, GetFolderName(backup));
            reporter.Finish();
            return new RestoreResult(restored, _fileCount, _directories.Count, _contentBytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            BackupError error = FileSystemHelper.IsDiskFull(exception) ? BackupError.NotEnoughSpace : BackupError.WriteFailed;
            throw new BackupException(error, "The restored files could not be written.", target, exception);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    /// <summary>"backup.tar.age" is restored to the folder "backup".</summary>
    internal static string GetFolderName(string backupPath)
    {
        string name = Path.GetFileName(backupPath);
        foreach (string extension in (string[])[".age", ".tar"])
        {
            if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^extension.Length];
            }
        }

        name = name.TrimEnd('.', ' ');
        return ArchivePath.IsSupportedName(name) ? name : FallbackName;
    }

    internal static FileStream OpenBackup(string backup)
    {
        try
        {
            return new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw BackupUnreadable(backup, exception);
        }
    }

    private static BackupException BackupUnreadable(string backup, Exception exception) =>
        new(BackupError.BackupUnreadable, "The backup file cannot be read.", backup, exception);

    private void Extract(AgeDecryptStream decrypted, string root, ProgressReporter reporter)
    {
        using var reader = new TarReader(decrypted, leaveOpen: true);
        bool isEmpty = true;
        while (ReadEntry(reader) is { } entry)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.EntryType == TarEntryType.GlobalExtendedAttributes)
            {
                continue;
            }

            string path = GetSafePath(root, entry);
            reporter.CurrentItem = entry.Name;
            isEmpty = false;
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    CreateDirectory(path, entry);
                    if (path != root)
                    {
                        _directories.Add((path, entry.ModificationTime.UtcDateTime));
                    }

                    break;
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile:
                    CreateDirectory(Path.GetDirectoryName(path)!, entry);
                    ExtractFile(entry, path);
                    break;
                default:
                    throw Unsafe(entry, "The archive contains a link or a special file.");
            }
        }

        if (isEmpty)
        {
            throw new BackupException(BackupError.InvalidArchive, "The file does not contain a tar archive.");
        }

        // Only the end of the stream proves that the backup is complete and undamaged.
        decrypted.CopyTo(Stream.Null);

        // Creating content changes the time of a folder, so set the times last and from the deepest folder.
        foreach ((string path, DateTime time) in _directories.AsEnumerable().Reverse())
        {
            SetLastWriteTime(path, time, Directory.SetLastWriteTimeUtc);
        }
    }

    private static TarEntry? ReadEntry(TarReader reader)
    {
        try
        {
            return reader.GetNextEntry();
        }
        catch (Exception exception) when (exception
            is InvalidDataException or EndOfStreamException or FormatException or ArgumentException
            or OverflowException or NotSupportedException)
        {
            throw new BackupException(BackupError.InvalidArchive, "The file does not contain a valid tar archive.", null, exception);
        }
    }

    private static string GetSafePath(string root, TarEntry entry)
    {
        string[]? names = ArchivePath.TryParse(entry.Name);
        if (names is null || (names.Length == 0 && entry.EntryType != TarEntryType.Directory))
        {
            throw Unsafe(entry, "The archive contains a path that is not safe to restore.");
        }

        // The names are already checked. This guards against a mistake in the rules.
        string path = Path.GetFullPath(Path.Combine([root, .. names]));
        if (path != root && !path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw Unsafe(entry, "The archive contains a path outside of the target folder.");
        }

        return path;
    }

    private static void CreateDirectory(string path, TarEntry entry)
    {
        if (File.Exists(path))
        {
            throw Unsafe(entry, "The archive uses the same path for a file and a folder.");
        }

        Directory.CreateDirectory(path);
    }

    private void ExtractFile(TarEntry entry, string path)
    {
        if (Path.Exists(path))
        {
            throw Unsafe(entry, "The archive contains the same path more than once.");
        }

        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            if (entry.DataStream is { } content)
            {
                CopyContent(content, output);
            }
        }

        SetLastWriteTime(path, entry.ModificationTime.UtcDateTime, File.SetLastWriteTimeUtc);
        _fileCount++;
    }

    private void CopyContent(Stream content, FileStream output)
    {
        byte[] buffer = new byte[AgePayload.ChunkSize];
        while (true)
        {
            int count;
            try
            {
                count = content.Read(buffer);
            }
            catch (EndOfStreamException exception)
            {
                throw new BackupException(BackupError.InvalidArchive, "The tar archive ends in the middle of a file.", null, exception);
            }

            if (count == 0)
            {
                return;
            }

            output.Write(buffer, 0, count);
            _contentBytes += count;
        }
    }

    private static void SetLastWriteTime(string path, DateTime time, Action<string, DateTime> set)
    {
        try
        {
            set(path, time);
        }
        catch (ArgumentOutOfRangeException)
        {
            // The archive has a time that the file system cannot store. The content matters more.
        }
    }

    private static string MoveToFinalName(string temporary, string target, string name)
    {
        for (int number = 1; ; number++)
        {
            string path = Path.Combine(target, number == 1 ? name : $"{name} ({number})");
            if (Path.Exists(path))
            {
                continue;
            }

            FileSystemHelper.Retry(() => Directory.Move(temporary, path));
            return path;
        }
    }

    private static BackupException Unsafe(TarEntry entry, string message) =>
        new(BackupError.UnsafeArchive, message, entry.Name);

    private static void TryDelete(string directory)
    {
        try
        {
            FileSystemHelper.Retry(() =>
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The drive may be gone. There is nothing else to do.
        }
    }
}
