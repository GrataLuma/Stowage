using Stowage.App.Infrastructure;
using Stowage.App.Localization;
using Stowage.Core.Backup;

namespace Stowage.App.ViewModels;

public sealed class RestoreViewModel : OperationViewModel
{
    private readonly Examination<long?> _backup;
    private string _backupPath = "";
    private string _targetPath = "";
    private string _password = "";
    private bool _isPasswordVisible;
    private RestoreResult? _result;

    public RestoreViewModel(IBackupService service, IShell shell)
        : base(service, shell)
    {
        _backup = new Examination<long?>(OnBackupExamined);
        ChooseBackupCommand = new RelayCommand(
            () => BackupPath = shell.PickFile(Text.Get("RestoreFileTitle"), Text.Get("FilterBackup")) ?? BackupPath);
        ChooseTargetCommand = new RelayCommand(() => TargetPath = shell.PickFolder(Text.Get("TargetTitle")) ?? TargetPath);
        OpenFolderCommand = new RelayCommand(() => shell.OpenFolder(_result!.RestoredPath));
    }

    public RelayCommand ChooseBackupCommand { get; }

    public RelayCommand ChooseTargetCommand { get; }

    public RelayCommand OpenFolderCommand { get; }

    public string BackupPath
    {
        get => _backupPath;
        set
        {
            if (SetProperty(ref _backupPath, CleanPath(value)))
            {
                ForgetRejection();
                OnFormChanged();
                ExamineBackup();
            }
        }
    }

    public string TargetPath
    {
        get => _targetPath;
        set
        {
            if (SetProperty(ref _targetPath, CleanPath(value)))
            {
                OnFormChanged();
            }
        }
    }

    public string Password
    {
        get => _password;
        set
        {
            if (SetProperty(ref _password, value))
            {
                ForgetRejection();
                OnFormChanged();
            }
        }
    }

    public bool IsPasswordVisible
    {
        get => _isPasswordVisible;
        set => SetProperty(ref _isPasswordVisible, value);
    }

    /// <summary>Only the size, because the number of files is not known without the password.</summary>
    public string? BackupSummary => _backup.Result is { } bytes ? Text.Format("BackupSize", Text.Size(bytes)) : null;

    /// <summary>Why the backup cannot be restored.</summary>
    public string? BackupFileError => _backup.Error is { } error ? ErrorText.For(error) : null;

    public string? ResultPath => _result?.RestoredPath;

    public string? ResultDetail => _result is null
        ? null
        : Text.Format("RestoreResultDetail", Text.Number(_result.FileCount), Text.Number(_result.DirectoryCount), Text.Size(_result.ContentBytes));

    public override string? Requirement =>
        !IsFullPath(BackupPath) ? Text.Get("NeedBackupFile")
        : Password.Length == 0 ? Text.Get("NeedPassword")
        : !IsFullPath(TargetPath) ? Text.Get("NeedTarget")
        : null;

    /// <summary>The last started examination of the backup file.</summary>
    internal Task Examination => _backup.Completion;

    /// <summary>Accepts items dropped from Explorer.</summary>
    public void Drop(IReadOnlyList<string> paths) => BackupPath = paths[0];

    internal override Task StartAsync()
    {
        _backup.Stop();
        return RunAsync(
            async (progress, token) =>
            {
                _result = await Service.RestoreAsync(BackupPath, TargetPath, Password, progress, token);
                Password = "";
                IsPasswordVisible = false;
                OnPropertyChanged(null);
            },
            "RestoreCancelled");
    }

    protected override void OnFormShown() => ExamineBackup(isRefresh: true);

    /// <summary>The password was rejected for the previous input.</summary>
    private void ForgetRejection()
    {
        if (IsPasswordRejected)
        {
            ShowMessage(null);
        }
    }

    private void ExamineBackup(bool isRefresh = false)
    {
        string backup = BackupPath;
        if (IsForm && IsFullPath(backup))
        {
            _backup.Start(async token => await Service.GetBackupSizeAsync(backup, token), isRefresh);
        }
        else
        {
            _backup.Clear();
        }
    }

    private void OnBackupExamined()
    {
        OnPropertyChanged(nameof(BackupSummary));
        OnPropertyChanged(nameof(BackupFileError));
    }
}
