using Stowage.App.Infrastructure;
using Stowage.Core.Backup;

namespace Stowage.App.ViewModels;

public sealed class MainViewModel(IBackupService service, IShell shell)
{
    public BackupViewModel Backup { get; } = new(service, shell);

    public RestoreViewModel Restore { get; } = new(service, shell);

    public bool IsRunning => Backup.IsRunning || Restore.IsRunning;

    /// <summary>Call after the language has changed.</summary>
    public void RefreshTexts()
    {
        Backup.RefreshTexts();
        Restore.RefreshTexts();
    }

    /// <summary>Cancels everything and waits until unfinished files are removed.</summary>
    public Task CancelAsync()
    {
        Backup.Cancel();
        Restore.Cancel();
        return Task.WhenAll(Backup.Running, Restore.Running);
    }
}
