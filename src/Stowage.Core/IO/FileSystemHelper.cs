namespace Stowage.Core.IO;

internal static class FileSystemHelper
{
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);
    private const int UnixNoSpace = 28;

    public static StringComparison PathComparison { get; } =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static bool IsDiskFull(Exception exception) =>
        exception.HResult is DiskFull or HandleDiskFull || (!OperatingSystem.IsWindows() && exception.HResult == UnixNoSpace);

    /// <summary>
    /// Adds the \\?\ prefix, which turns off path normalization. Without it, Windows would open "name" instead of
    /// a file called "name." and refuse files with reserved names.
    /// </summary>
    public static string ToExactPath(string fullPath)
    {
        if (!OperatingSystem.IsWindows()
            || fullPath.StartsWith(@"\\?\", StringComparison.Ordinal)
            || fullPath.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return fullPath;
        }

        return fullPath.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + fullPath[2..]
            : @"\\?\" + fullPath;
    }

    /// <summary>Reverses <see cref="ToExactPath"/> for messages and results.</summary>
    public static string ToDisplayPath(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
        {
            return @"\\" + path[8..];
        }

        return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
    }

    /// <summary>
    /// Repeats an operation that fails while an antivirus or an indexer briefly holds new files open.
    /// </summary>
    public static void Retry(Action operation)
    {
        const int attempts = 20;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                operation();
                return;
            }
            catch (Exception exception) when (attempt < attempts && exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
