using System.Text;
using Stowage.Core.Age;
using Stowage.Core.IO;

namespace Stowage.Core.Backup;

/// <param name="FullPath">Exact path for opening the item, see <see cref="FileSystemHelper.ToExactPath"/>.</param>
/// <param name="ArchivePath">Path in the archive, separated by "/" and without a trailing separator.</param>
internal sealed record SourceEntry(
    string FullPath,
    string ArchivePath,
    bool IsDirectory,
    long Length,
    DateTime LastWriteTimeUtc,
    bool IsCloudOnly);

internal sealed record SourceScan(IReadOnlyList<SourceEntry> Entries, long ContentBytes);

/// <summary>Lists the content of the source. Everything that has to be left out goes to a callback.</summary>
internal sealed class SourceScanner(Action<SourceProblem> onProblem, CancellationToken cancellationToken)
{
    private const FileAttributes CloudOnlyAttributes =
        FileAttributes.Offline
        | (FileAttributes)0x00040000 // FILE_ATTRIBUTE_RECALL_ON_OPEN
        | (FileAttributes)0x00400000; // FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS

    private const int TarBlockSize = 512;

    // The defaults would silently leave out hidden, system and inaccessible items.
    private static readonly EnumerationOptions AllItems = new()
    {
        AttributesToSkip = FileAttributes.None,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
    };

    private readonly List<SourceEntry> _entries = [];

    public SourceScan Scan(string sourcePath)
    {
        string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourcePath));
        string exactPath = FileSystemHelper.ToExactPath(fullPath);
        FileSystemInfo source = Directory.Exists(exactPath) ? new DirectoryInfo(exactPath) : new FileInfo(exactPath);
        if (!source.Exists)
        {
            throw new BackupException(BackupError.SourceNotFound, "The source does not exist.", fullPath);
        }

        if (IsLink(source) != false)
        {
            throw new BackupException(BackupError.SourceIsLink, "The source is a link. Select its target instead.", fullPath);
        }

        // The root of a drive has no name, so use its letter.
        string name = Path.GetFileName(fullPath);
        if (name.Length == 0)
        {
            name = fullPath.TrimEnd(Path.DirectorySeparatorChar, ':');
        }

        if (!ArchivePath.IsSupportedName(name))
        {
            throw new BackupException(BackupError.UnsupportedSourceName, "The source has a name that cannot be restored.", fullPath);
        }

        if (source is DirectoryInfo directory)
        {
            List<FileSystemInfo> children;
            try
            {
                children = List(directory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new BackupException(BackupError.SourceUnreadable, "The source folder cannot be read.", fullPath, exception);
            }

            AddDirectory(directory, name, children);
        }
        else
        {
            AddFile((FileInfo)source, name);
        }

        return new SourceScan(_entries, _entries.Sum(entry => entry.Length));
    }

    /// <summary>Size of the encrypted output. Slightly overestimates the size of tar headers.</summary>
    public static long EstimateOutputBytes(SourceScan scan)
    {
        const int endOfArchive = 2 * TarBlockSize;
        const int timeAndRecordOverhead = 64;
        const int ageHeader = 256;

        long archive = endOfArchive;
        foreach (SourceEntry entry in scan.Entries)
        {
            int extendedAttributes = Encoding.UTF8.GetByteCount(entry.ArchivePath) + timeAndRecordOverhead;
            archive += (2 * TarBlockSize) + RoundUp(extendedAttributes) + RoundUp(entry.Length);
        }

        long chunks = (archive + AgePayload.ChunkSize - 1) / AgePayload.ChunkSize;
        return ageHeader + archive + (chunks * ChaChaPoly.TagSize);
    }

    private static long RoundUp(long length) => (length + TarBlockSize - 1) / TarBlockSize * TarBlockSize;

    private void AddDirectory(DirectoryInfo directory, string archivePath, List<FileSystemInfo> children)
    {
        // NTFS updates the times in a folder listing with a delay, so ask for the real one.
        directory.Refresh();
        _entries.Add(new SourceEntry(directory.FullName, archivePath, true, 0, directory.LastWriteTimeUtc, false));

        // Names that differ only in case can exist in folders with case sensitivity turned on.
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (FileSystemInfo child in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (IsLink(child))
            {
                case null:
                    Report(child, SourceProblemReason.Unreadable, "The item cannot be examined.");
                    continue;
                case true:
                    Report(child, SourceProblemReason.Link, "Links are not followed.");
                    continue;
            }

            if (!ArchivePath.IsSupportedName(child.Name) || !usedNames.Add(child.Name))
            {
                Report(child, SourceProblemReason.UnsupportedName, "An item with this name cannot be restored.");
                continue;
            }

            string childPath = $"{archivePath}/{child.Name}";
            if (child is FileInfo file)
            {
                AddFile(file, childPath);
                continue;
            }

            var childDirectory = (DirectoryInfo)child;
            List<FileSystemInfo> grandchildren;
            try
            {
                grandchildren = List(childDirectory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Report(child, SourceProblemReason.Unreadable, exception.Message);
                continue;
            }

            AddDirectory(childDirectory, childPath, grandchildren);
        }
    }

    private void AddFile(FileInfo file, string archivePath) =>
        _entries.Add(new SourceEntry(
            file.FullName,
            archivePath,
            false,
            file.Length,
            file.LastWriteTimeUtc,
            (file.Attributes & CloudOnlyAttributes) != 0));

    private void Report(FileSystemInfo item, SourceProblemReason reason, string message) =>
        onProblem(new SourceProblem(FileSystemHelper.ToDisplayPath(item.FullName), reason, message));

    private static List<FileSystemInfo> List(DirectoryInfo directory) =>
        [.. directory.EnumerateFileSystemInfos("*", AllItems).OrderBy(item => item.Name, StringComparer.Ordinal)];

    private static bool? IsLink(FileSystemInfo item)
    {
        if (!item.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return false;
        }

        return OperatingSystem.IsWindows() ? NativeMethods.IsNameSurrogate(item.FullName) : item.LinkTarget is not null;
    }
}
