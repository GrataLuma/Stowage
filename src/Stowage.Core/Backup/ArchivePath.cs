using System.Text;

namespace Stowage.Core.Backup;

/// <summary>
/// Rules for paths in the archive. Backup and restore share them, so that a backup never contains an item that
/// the restore would refuse.
/// </summary>
internal static class ArchivePath
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>Tells whether a single file or folder name can be restored on Windows without changing its meaning.</summary>
    public static bool IsSupportedName(string name)
    {
        if (name.Length == 0
            || name[^1] is '.' or ' ' // Windows drops these, which also covers "." and "..".
            || name.Any(character => character < ' ' || "\\/:*?\"<>|".Contains(character))
            || !IsValidUnicode(name))
        {
            return false;
        }

        // Older versions of Windows open the device even when the name has an extension.
        string stem = name.Split('.')[0].TrimEnd(' ');
        return !ReservedNames.Contains(stem);
    }

    /// <summary>Splits an untrusted path from the archive into names that are safe to combine with a folder.</summary>
    /// <returns>An empty array for the root of the archive ("./"), or null if the path is not safe.</returns>
    public static string[]? TryParse(string path)
    {
        string trimmed = path.EndsWith('/') ? path[..^1] : path;
        string[] names = trimmed.Split('/');

        // Other tools often store paths as "./folder/file".
        if (names[0] == ".")
        {
            names = names[1..];
        }

        return names.All(IsSupportedName) ? names : null;
    }

    private static bool IsValidUnicode(string name)
    {
        for (int position = 0; position < name.Length;)
        {
            if (!Rune.TryGetRuneAt(name, position, out Rune rune))
            {
                return false;
            }

            position += rune.Utf16SequenceLength;
        }

        return true;
    }
}
