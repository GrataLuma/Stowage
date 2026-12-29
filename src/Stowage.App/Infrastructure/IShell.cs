using Stowage.Core.Backup;

namespace Stowage.App.Infrastructure;

public enum SkipAnswer
{
    CancelBackup,
    Skip,
    SkipAll,
}

/// <summary>Everything that view models need from Windows: dialogs, the clipboard, Explorer and printing.</summary>
public interface IShell
{
    string? PickFolder(string title);

    string? PickFile(string title, string? filter);

    string? PickNewFile(string title, string suggestedName, string filter);

    /// <summary>May be called from any thread.</summary>
    Task<SkipAnswer> AskToSkipAsync(SourceProblem problem);

    void ShowInFolder(string path);

    void OpenFolder(string path);

    /// <returns>False if another program blocks the clipboard.</returns>
    bool CopyFile(string path);

    /// <summary>Keeps the password out of the clipboard history and the cloud clipboard.</summary>
    /// <returns>False if another program blocks the clipboard.</returns>
    bool CopyPassword(string password);

    void PrintPassword(string password);
}
