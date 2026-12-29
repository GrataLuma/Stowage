using Stowage.App.Infrastructure;
using Stowage.App.Localization;
using Stowage.App.ViewModels;
using Stowage.Core.Age;
using Stowage.Core.Backup;

namespace Stowage.App.Tests;

public class RestoreViewModelTests
{
    private readonly FakeBackupService _service = new();
    private readonly FakeShell _shell = new();
    private readonly RestoreViewModel _restore;

    public RestoreViewModelTests() => _restore = new RestoreViewModel(_service, _shell);

    [Fact]
    public async Task RestoresAndForgetsPassword()
    {
        Assert.Equal(Text.Get("NeedBackupFile"), _restore.Requirement);
        _restore.Drop([@"C:\backup.tar.age"]);
        Assert.Equal(Text.Get("NeedPassword"), _restore.Requirement);

        // Unlike for a new backup, any password is accepted, because another tool may have created the file.
        _restore.Password = "x";
        Assert.Equal(Text.Get("NeedTarget"), _restore.Requirement);
        _restore.TargetPath = @"C:\target";
        Assert.Null(_restore.Requirement);

        await _restore.StartAsync();

        Assert.True(_restore.IsFinished);
        Assert.Equal(("restored", ""), (_restore.ResultPath, _restore.Password));
        _restore.OpenFolderCommand.Execute(null);
        Assert.Equal(["open restored"], _shell.Actions);
    }

    [Fact]
    public async Task SizeIsShownRightAfterSelection()
    {
        _restore.BackupPath = @"C:\backup.tar.age";
        await _restore.Examination;
        Assert.Equal(Text.Format("BackupSize", Text.Size(2048)), _restore.BackupSummary);
        Assert.Null(_restore.BackupFileError);

        // It must not disappear for a moment when the form returns, because the password field would jump.
        _service.Restore = _ => throw new AgeException(AgeError.WrongPassphraseOrDamagedHeader, "");
        var sizes = new List<string?>();
        _restore.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(_restore.BackupSummary))
            {
                sizes.Add(_restore.BackupSummary);
            }
        };
        await _restore.StartAsync();
        await _restore.Examination;
        Assert.NotEmpty(sizes);
        Assert.DoesNotContain(null, sizes);

        _service.GetBackupSize = () => throw new BackupException(BackupError.BackupUnreadable, "");
        _restore.BackupPath = @"C:\missing.age";
        Assert.Null(_restore.BackupSummary);
        await _restore.Examination;
        Assert.Null(_restore.BackupSummary);
        Assert.Equal(Text.Get("ErrorBackupUnreadable"), _restore.BackupFileError);

        _restore.BackupPath = "";
        Assert.Null(_restore.BackupFileError);
    }

    [Fact]
    public async Task WrongPasswordIsExplained()
    {
        _service.Restore = _ => throw new AgeException(AgeError.WrongPassphraseOrDamagedHeader, "");

        await _restore.StartAsync();

        Assert.True(_restore.IsForm && _restore.IsError);
        Assert.Equal(Text.Get("ErrorWrongPassphraseOrDamagedHeader"), _restore.Message);
        Assert.True(_restore.IsPasswordRejected);

        // The user has started to correct it.
        _restore.Password = "y";
        Assert.False(_restore.IsPasswordRejected);
        Assert.Null(_restore.Message);

        // The password may be right for another file.
        await _restore.StartAsync();
        Assert.True(_restore.IsPasswordRejected);
        _restore.BackupPath = @"C:\other.age";
        Assert.False(_restore.IsPasswordRejected);
        Assert.Null(_restore.Message);
    }

    [Fact]
    public async Task ClosingWaitsForCleanup()
    {
        var cleanedUp = new TaskCompletionSource();
        _service.Restore = async token =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            finally
            {
                await cleanedUp.Task;
            }

            throw new InvalidOperationException();
        };
        var main = new MainViewModel(_service, _shell);
        (main.Restore.BackupPath, main.Restore.Password, main.Restore.TargetPath) = (@"C:\b.age", "x", @"C:\t");
        main.Restore.StartCommand.Execute(null);
        Assert.True(main.IsRunning);

        Task closing = main.CancelAsync();
        Assert.False(closing.IsCompleted);
        cleanedUp.SetResult();
        await closing;

        Assert.False(main.IsRunning);
    }
}
