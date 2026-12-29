using System.Runtime.InteropServices;

namespace Stowage.Core.IO;

/// <param name="AvailableBytes">Free space for the current user, or null if unknown.</param>
/// <param name="MaxFileBytes">File size limit that matters in practice, or null.</param>
internal sealed record VolumeInfo(long? AvailableBytes, long? MaxFileBytes)
{
    private const long FatMaxFileBytes = uint.MaxValue;

    public static VolumeInfo Get(string directory)
    {
        long? available;
        string? format;
        if (OperatingSystem.IsWindows())
        {
            // DriveInfo supports neither network folders nor drives mounted to a folder.
            available = NativeMethods.GetAvailableBytes(directory);
            format = NativeMethods.GetFileSystemName(directory);
        }
        else
        {
            var drive = new DriveInfo(directory);
            available = drive.AvailableFreeSpace;
            format = drive.DriveFormat;
        }

        return new VolumeInfo(available, IsFat(format) ? FatMaxFileBytes : null);
    }

    private static bool IsFat(string? format) => format?.ToUpperInvariant() is "FAT" or "FAT32" or "VFAT" or "MSDOS";
}

internal static class NativeMethods
{
    private const int MaxPath = 32768;
    private const uint NameSurrogateFlag = 0x20000000;
    private static readonly nint InvalidHandle = -1;

    public static long? GetAvailableBytes(string directory) =>
        GetDiskFreeSpaceEx(WithSeparator(directory), out ulong available, out _, out _)
            ? (long)Math.Min(available, long.MaxValue)
            : null;

    public static string? GetFileSystemName(string directory)
    {
        var root = new char[MaxPath];
        if (!GetVolumePathName(directory, root, root.Length))
        {
            return null;
        }

        var name = new char[261];
        return GetVolumeInformation(ToText(root), null, 0, out _, out _, out _, name, name.Length) ? ToText(name) : null;
    }

    /// <summary>
    /// Tells symbolic links and junctions from other reparse points, such as OneDrive files, which hold real data.
    /// </summary>
    /// <returns>Null if the item cannot be examined.</returns>
    public static bool? IsNameSurrogate(string path)
    {
        nint handle = FindFirstFile(path, out FindData data);
        if (handle == InvalidHandle)
        {
            return null;
        }

        FindClose(handle);
        return ((FileAttributes)data.Attributes).HasFlag(FileAttributes.ReparsePoint)
            && (data.ReparseTag & NameSurrogateFlag) != 0;
    }

    /// <summary>The application was installed from an MSIX package.</summary>
    public static bool IsPackaged()
    {
        const int noPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE
        int length = 0;
        return GetCurrentPackageFullName(ref length, null) != noPackage;
    }

    private static string WithSeparator(string directory) =>
        Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar;

    private static string ToText(char[] buffer) => new(buffer, 0, Array.IndexOf(buffer, '\0'));

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref int length, char[]? name);

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string directory, out ulong available, out ulong total, out ulong free);

    [DllImport("kernel32.dll", EntryPoint = "GetVolumePathNameW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumePathName(string path, [Out] char[] root, int rootLength);

    [DllImport("kernel32.dll", EntryPoint = "GetVolumeInformationW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeInformation(
        string root, char[]? label, int labelLength, out uint serial, out uint maxComponent, out uint flags,
        [Out] char[] fileSystem, int fileSystemLength);

    [DllImport("kernel32.dll", EntryPoint = "FindFirstFileW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindFirstFile(string path, out FindData data);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindClose(nint handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct FindData
    {
        public uint Attributes;
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public uint SizeHigh;
        public uint SizeLow;
        public uint ReparseTag;
        public uint Reserved;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string FileName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
        public string AlternateFileName;
    }
}
