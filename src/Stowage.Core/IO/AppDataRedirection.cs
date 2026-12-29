namespace Stowage.Core.IO;

/// <summary>
/// When an application installed from an MSIX package creates files in AppData, Windows silently puts them in
/// a private folder. Other programs do not see them there, and uninstalling the application deletes them.
/// A backup must never end like that.
/// </summary>
internal static class AppDataRedirection
{
    private static readonly Lazy<string[]> Folders = new(() =>
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData"),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    ]);

    /// <summary>New files in this folder would be redirected.</summary>
    public static bool AppliesTo(string directory) =>
        OperatingSystem.IsWindows() && NativeMethods.IsPackaged() && IsInAppData(directory);

    internal static bool IsInAppData(string directory)
    {
        string path = WithSeparator(FileSystemHelper.ToDisplayPath(Path.GetFullPath(directory)));
        return Folders.Value.Any(folder => folder.Length > 0 && path.StartsWith(WithSeparator(folder), FileSystemHelper.PathComparison));
    }

    private static string WithSeparator(string path) =>
        Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;
}
