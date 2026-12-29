using System.Formats.Tar;
using System.Security.Cryptography;
using Stowage.Core.Age;
using Stowage.Core.IO;

namespace Stowage.Core.Backup;

/// <summary>Creates one backup. Not reusable.</summary>
internal sealed class BackupCreator(
    BackupServiceOptions options,
    string password,
    Func<SourceProblem, CancellationToken, Task<bool>>? confirmSkip,
    IProgress<BackupProgress>? progress,
    CancellationToken cancellationToken)
{
    private const string PartialSuffix = ".partial";

    /// <summary>
    /// How much data may wait in the memory of Windows. Without a limit, a slow drive would seem to finish
    /// quickly, and then the backup would stand still for minutes, without progress and deaf to cancellation.
    /// </summary>
    private const int MaxUnsavedBytes = 16 * 1024 * 1024;

    private readonly List<SourceProblem> _skipped = [];
    private readonly HashSet<SourceEntry> _excluded = [];

    private sealed record WrittenEntry(string Name, bool IsDirectory, long Length);

    private sealed record Archive(IReadOnlyList<WrittenEntry> Entries, byte[] Hash);

    public BackupResult Create(string sourcePath, string outputPath)
    {
        string output = Path.GetFullPath(outputPath);
        CheckOutputPath(sourcePath, output);
        options.CheckRedirection(Path.GetDirectoryName(output)!);
        SourceScan scan = new SourceScanner(HandleProblem, cancellationToken).Scan(sourcePath);
        CheckVolume(scan, output);

        while (true)
        {
            try
            {
                return CreateOutput(scan, output);
            }
            catch (SourceReadException exception)
            {
                // The file failed in the middle, when a part of it was already in the archive. The only way to
                // leave it out is to start again without it.
                Exclude(exception, scan);
            }
        }
    }

    public static void CheckOutputPath(string sourcePath, string output)
    {
        string source = Path.GetFullPath(sourcePath);
        string sourceFolder = Path.EndsInDirectorySeparator(source) ? source : source + Path.DirectorySeparatorChar;
        if (output.StartsWith(sourceFolder, FileSystemHelper.PathComparison))
        {
            throw new BackupException(BackupError.OutputInsideSource, "The backup cannot be stored in the folder being backed up.", output);
        }

        foreach ((string path, BackupError error) in ((string, BackupError)[])[(output, BackupError.OutputExists), (output + PartialSuffix, BackupError.UnfinishedOutputExists)])
        {
            if (Path.Exists(path))
            {
                throw new BackupException(error, "The output file already exists.", path);
            }
        }
    }

    private void CheckVolume(SourceScan scan, string output)
    {
        VolumeInfo volume = options.GetVolume(Path.GetDirectoryName(output)!);
        long estimate = SourceScanner.EstimateOutputBytes(scan);
        if (estimate > volume.MaxFileBytes)
        {
            throw new BackupException(BackupError.OutputTooLargeForDrive, "The output drive does not support files this large.", output);
        }

        if (estimate > volume.AvailableBytes)
        {
            throw new BackupException(BackupError.NotEnoughSpace, "There is not enough free space for the backup.", output);
        }
    }

    private BackupResult CreateOutput(SourceScan scan, string output)
    {
        string partial = output + PartialSuffix;
        bool created = false;
        try
        {
            Archive archive;
            using (Stream file = options.CreateOutput(partial))
            {
                created = true;
                archive = WriteArchive(scan, file);
                file.Flush();

                // Do not verify data that may exist only in the memory of this process.
                (file as FileStream)?.Flush(flushToDisk: true);
            }

            long outputBytes = Verify(partial, archive);
            cancellationToken.ThrowIfCancellationRequested();
            FileSystemHelper.Retry(() => File.Move(partial, output, overwrite: false));
            created = false;

            int directories = archive.Entries.Count(entry => entry.IsDirectory);
            return new BackupResult(
                output,
                outputBytes,
                archive.Entries.Count - directories,
                directories,
                archive.Entries.Sum(entry => entry.Length),
                _skipped);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            BackupError error = FileSystemHelper.IsDiskFull(exception) ? BackupError.NotEnoughSpace : BackupError.WriteFailed;
            throw new BackupException(error, "The backup could not be written.", output, exception);
        }
        finally
        {
            if (created)
            {
                TryDelete(partial);
            }
        }
    }

    private Archive WriteArchive(SourceScan scan, Stream file)
    {
        var reporter = new ProgressReporter(progress, BackupPhase.Encrypting, scan.ContentBytes);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long unsavedBytes = 0;
        var paced = new MonitoredStream(file, cancellationToken, onBytes: count =>
        {
            unsavedBytes += count;
            if (unsavedBytes >= MaxUnsavedBytes)
            {
                (file as FileStream)?.Flush(flushToDisk: true);
                unsavedBytes = 0;
            }
        });
        using var encrypted = new AgeEncryptStream(paced, password, options.WorkFactor, leaveOpen: true);
        var monitored = new MonitoredStream(encrypted, cancellationToken, hash);

        // Disposing the writer ends the archive, so it must happen only after everything was written.
        var writer = new TarWriter(monitored, TarEntryFormat.Pax, leaveOpen: true);
        var entries = new List<WrittenEntry>(scan.Entries.Count);
        foreach (SourceEntry entry in scan.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_excluded.Contains(entry))
            {
                continue;
            }

            if (entry.IsDirectory)
            {
                string name = entry.ArchivePath + "/";
                writer.WriteEntry(CreateEntry(TarEntryType.Directory, name, entry.LastWriteTimeUtc));
                entries.Add(new WrittenEntry(name, true, 0));
                continue;
            }

            reporter.CurrentItem = FileSystemHelper.ToDisplayPath(entry.FullPath);
            SourceFileStream content;
            try
            {
                content = SourceFileStream.Open(entry, reporter.Add, cancellationToken);
            }
            catch (SourceReadException exception)
            {
                Exclude(exception, scan);
                continue;
            }

            using (content)
            {
                PaxTarEntry tarEntry = CreateEntry(TarEntryType.RegularFile, entry.ArchivePath, content.LastWriteTimeUtc);
                tarEntry.DataStream = content;
                writer.WriteEntry(tarEntry);
                content.ThrowIfChanged();
                entries.Add(new WrittenEntry(entry.ArchivePath, false, content.Length));
            }
        }

        writer.Dispose();
        encrypted.Complete();
        reporter.Finish();
        return new Archive(entries, hash.GetHashAndReset());
    }

    private static PaxTarEntry CreateEntry(TarEntryType type, string name, DateTime lastWriteTimeUtc)
    {
        // Tar entries in .NET do not accept earlier times.
        DateTime time = lastWriteTimeUtc < DateTime.UnixEpoch ? DateTime.UnixEpoch : lastWriteTimeUtc;
        return new PaxTarEntry(type, name) { ModificationTime = time };
    }

    /// <summary>Decrypts the file again and compares it with what was meant to be written.</summary>
    /// <returns>Size of the file.</returns>
    private long Verify(string path, Archive expected)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
            var reporter = new ProgressReporter(progress, BackupPhase.Verifying, file.Length);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var decrypted = new AgeDecryptStream(
                new MonitoredStream(file, cancellationToken, onBytes: reporter.Add),
                password);
            var content = new MonitoredStream(decrypted, cancellationToken, hash);

            using var reader = new TarReader(content, leaveOpen: true);
            foreach (WrittenEntry entry in expected.Entries)
            {
                reporter.CurrentItem = entry.Name;
                TarEntry? actual = reader.GetNextEntry();
                if (actual is null
                    || actual.Name != entry.Name
                    || actual.EntryType != (entry.IsDirectory ? TarEntryType.Directory : TarEntryType.RegularFile)
                    || actual.Length != entry.Length)
                {
                    throw VerificationFailed(path);
                }
            }

            if (reader.GetNextEntry() is not null)
            {
                throw VerificationFailed(path);
            }

            // Only the end of the stream proves that the file is complete.
            content.CopyTo(Stream.Null);
            if (!hash.GetHashAndReset().AsSpan().SequenceEqual(expected.Hash))
            {
                throw VerificationFailed(path);
            }

            reporter.Finish();
            return file.Length;
        }
        catch (Exception exception) when (exception is AgeException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            throw VerificationFailed(path, exception);
        }
    }

    private static BackupException VerificationFailed(string path, Exception? innerException = null) =>
        new(BackupError.VerificationFailed, "The written backup does not match the source.", path, innerException);

    private void Exclude(SourceReadException exception, SourceScan scan)
    {
        string path = FileSystemHelper.ToDisplayPath(exception.Entry.FullPath);
        if (scan.Entries.Count == 1)
        {
            throw new BackupException(BackupError.SourceUnreadable, "The source file cannot be read.", path, exception.InnerException);
        }

        HandleProblem(new SourceProblem(path, SourceProblemReason.Unreadable, exception.Message));
        _excluded.Add(exception.Entry);
    }

    private void HandleProblem(SourceProblem problem)
    {
        if (problem.Reason != SourceProblemReason.Link)
        {
            if (confirmSkip is null)
            {
                throw new BackupException(BackupError.SourceUnreadable, problem.Message, problem.Path);
            }

            // Runs on a thread pool thread without a synchronization context, so waiting cannot deadlock.
            if (!confirmSkip(problem, cancellationToken).GetAwaiter().GetResult())
            {
                throw new OperationCanceledException("The backup was cancelled because of an item that cannot be backed up.");
            }
        }

        _skipped.Add(problem);
    }

    private static void TryDelete(string path)
    {
        try
        {
            FileSystemHelper.Retry(() => File.Delete(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The drive may be gone. The file keeps the ".partial" name, so it cannot be mistaken for a backup.
        }
    }
}
