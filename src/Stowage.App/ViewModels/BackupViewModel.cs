using System.IO;
using Stowage.App.Infrastructure;
using Stowage.App.Localization;
using Stowage.Core.Backup;
using Stowage.Core.Passwords;

namespace Stowage.App.ViewModels;

/// <summary>A line about an item that is not in the backup.</summary>
public sealed record SkippedItem(string Path, string Reason)
{
    /// <summary>Screen readers use this.</summary>
    public override string ToString() => $"{Path}: {Reason}";
}

public sealed class BackupViewModel : OperationViewModel
{
    private const string Extension = ".tar.age";

    private readonly TimeProvider _time;
    private readonly Examination<SourceAnalysis> _source;
    private readonly Examination<OutputAnalysis> _output;
    private string _sourcePath = "";
    private string _outputPath = "";
    private string _password = "";
    private string _passwordAgain = "";
    private string? _generatedPassword;
    private bool _isPasswordVisible;
    private bool _isPasswordSaved;
    private BackupResult? _result;
    private string? _noticeKey;

    public BackupViewModel(IBackupService service, IShell shell, TimeProvider? time = null)
        : base(service, shell)
    {
        _time = time ?? TimeProvider.System;
        _source = new Examination<SourceAnalysis>(OnAnalysisChanged);
        _output = new Examination<OutputAnalysis>(OnAnalysisChanged);
        ChooseFolderCommand = new RelayCommand(() => SourcePath = shell.PickFolder(Text.Get("SourceTitle")) ?? SourcePath);
        ChooseFileCommand = new RelayCommand(() => SourcePath = shell.PickFile(Text.Get("SourceTitle"), null) ?? SourcePath);
        ChooseOutputCommand = new RelayCommand(ChooseOutput);
        GenerateCommand = new RelayCommand(Generate);
        CopyPasswordCommand = new RelayCommand(CopyPassword);
        PrintPasswordCommand = new RelayCommand(() => shell.PrintPassword(Password));
        ShowInFolderCommand = new RelayCommand(() => shell.ShowInFolder(_result!.OutputPath));
        CopyFileCommand = new RelayCommand(CopyFile);
    }

    public RelayCommand ChooseFolderCommand { get; }

    public RelayCommand ChooseFileCommand { get; }

    public RelayCommand ChooseOutputCommand { get; }

    public RelayCommand GenerateCommand { get; }

    public RelayCommand CopyPasswordCommand { get; }

    public RelayCommand PrintPasswordCommand { get; }

    public RelayCommand ShowInFolderCommand { get; }

    public RelayCommand CopyFileCommand { get; }

    public string SourcePath
    {
        get => _sourcePath;
        set
        {
            if (SetProperty(ref _sourcePath, CleanPath(value)))
            {
                OnFormChanged();
                AnalyzeSource();
                AnalyzeOutput();
            }
        }
    }

    public string OutputPath
    {
        get => _outputPath;
        set
        {
            if (SetProperty(ref _outputPath, CleanPath(value)))
            {
                OnFormChanged();
                AnalyzeOutput();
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
                OnPropertyChanged(nameof(IsPasswordGenerated));
                OnFormChanged();
            }
        }
    }

    public string PasswordAgain
    {
        get => _passwordAgain;
        set
        {
            if (SetProperty(ref _passwordAgain, value))
            {
                OnFormChanged();
            }
        }
    }

    public bool IsPasswordVisible
    {
        get => _isPasswordVisible;
        set => SetProperty(ref _isPasswordVisible, value);
    }

    /// <summary>A generated password is lost after the backup, so the user has to confirm that it is saved.</summary>
    public bool IsPasswordGenerated => Password.Length > 0 && Password == _generatedPassword;

    public bool IsPasswordSaved
    {
        get => _isPasswordSaved;
        set
        {
            if (SetProperty(ref _isPasswordSaved, value))
            {
                OnFormChanged();
            }
        }
    }

    public override bool HasTwoPhases => true;

    public string PasswordHint => Text.Format("PasswordHint", PasswordRules.MinimumLength, PasswordRules.GeneratedWordCount);

    public bool IsAnalyzing => _source.IsRunning;

    public string? AnalysisSummary =>
        IsAnalyzing ? Text.Get("AnalysisRunning")
        : _source.Result is { } analysis ? Text.Format("AnalysisSummary", Text.Number(analysis.FileCount), Text.Number(analysis.DirectoryCount), Text.Size(analysis.ContentBytes))
        : null;

    /// <summary>What the user should know about the source, one line for each fact.</summary>
    public string? AnalysisDetails => _source.Result is { } analysis ? string.Join(Environment.NewLine, GetDetails(analysis)) : null;

    /// <summary>Why the source cannot be backed up.</summary>
    public string? SourceError => _source.Error is { } error ? ErrorText.For(error) : null;

    /// <summary>Why the backup cannot be saved to the selected place.</summary>
    public string? OutputError =>
        _output.Error is { } error ? ErrorText.For(error)
        : _output.Result is not { } output || _source.Result is not { EstimatedOutputBytes: var bytes } ? null
        : !output.AllowsFileOf(bytes) ? Text.Format("AnalysisFileLimit", Text.Size(bytes))
        : !output.HasSpaceFor(bytes) ? Text.Format("AnalysisSpace", Text.Size(bytes), Text.Size(output.AvailableBytes!.Value))
        : null;

    /// <summary>Short information about the last action, such as copying to the clipboard.</summary>
    public string? Notice => _noticeKey is null ? null : Text.Get(_noticeKey);

    public bool IsComplete => _result?.IsComplete ?? false;

    public string ResultTitle => Text.Get(IsComplete ? "BackupComplete" : "BackupIncomplete");

    public string? ResultPath => _result?.OutputPath;

    public string? ResultDetail => _result is null
        ? null
        : Text.Format("BackupResultDetail", Text.Number(_result.FileCount), Text.Number(_result.DirectoryCount), Text.Size(_result.OutputBytes));

    public string? SkippedTitle => _result is null ? null : Text.Format("BackupIncompleteDetail", _result.Skipped.Count);

    public IReadOnlyList<SkippedItem> Skipped =>
        _result is null ? [] : [.. _result.Skipped.Select(item => new SkippedItem(item.Path, ErrorText.For(item)))];

    public override string? Requirement =>
        !IsFullPath(SourcePath) ? Text.Get("NeedSource")
        : Password.Length == 0 ? Text.Get("NeedPassword")
        : !PasswordRules.IsLongEnough(Password) ? Text.Format("NeedLongerPassword", PasswordRules.MinimumLength)
        : !IsPasswordGenerated && Password != PasswordAgain ? Text.Get("NeedSamePasswords")
        : IsPasswordGenerated && !IsPasswordSaved ? Text.Get("NeedPasswordSaved")
        : !IsFullPath(OutputPath) ? Text.Get("NeedOutput")
        : null;

    /// <summary>The last started analysis.</summary>
    internal Task Analysis => Task.WhenAll(_source.Completion, _output.Completion);

    /// <summary>Accepts items dropped from Explorer.</summary>
    public void Drop(IReadOnlyList<string> paths)
    {
        if (paths.Count == 1)
        {
            ShowMessage(null);
            SourcePath = paths[0];
        }
        else
        {
            ShowMessage(() => Text.Get("DropOnlyOne"), isError: true);
        }
    }

    internal override async Task StartAsync()
    {
        _source.Stop();
        _output.Stop();
        ShowNotice(null);
        bool skipAll = false;

        await RunAsync(
            async (progress, token) =>
            {
                OutputPath = await ResolveOutputAsync(OutputPath).WaitAsync(token);
                _result = await Service.CreateAsync(SourcePath, OutputPath, Password, ConfirmSkipAsync, progress, token);
                ForgetInput();
            },
            "BackupCancelled");

        async Task<bool> ConfirmSkipAsync(SourceProblem problem, CancellationToken token)
        {
            if (skipAll)
            {
                return true;
            }

            SkipAnswer answer = await Shell.AskToSkipAsync(problem);
            skipAll = answer == SkipAnswer.SkipAll;
            return answer != SkipAnswer.CancelBackup;
        }
    }

    /// <summary>
    /// Completes a typed path that is a folder or has no extension. In the background, because a drive that is
    /// busy, asleep or disconnected can take many seconds to answer.
    /// </summary>
    private Task<string> ResolveOutputAsync(string path) =>
        Task.Run(() => AddExtension(Directory.Exists(path) ? Path.Combine(path, SuggestedName()) : path));

    private static string AddExtension(string path) =>
        path.EndsWith(".age", StringComparison.OrdinalIgnoreCase) ? path : path + Extension;

    /// <summary>Does not reveal what is inside.</summary>
    private string SuggestedName() => $"backup-{_time.GetLocalNow():yyyy-MM-dd-HHmm}{Extension}";

    private void ChooseOutput()
    {
        if (Shell.PickNewFile(Text.Get("OutputTitle"), SuggestedName(), Text.Get("FilterNewBackup")) is { } path)
        {
            // Windows completes a name without an extension only with ".age".
            bool isShort = path.EndsWith(".age", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
            OutputPath = AddExtension(isShort ? path[..^".age".Length] : path);
        }
    }

    private void Generate()
    {
        _generatedPassword = PasswordRules.Generate();
        IsPasswordSaved = false;
        ShowNotice(null);
        IsPasswordVisible = true;
        PasswordAgain = "";
        Password = _generatedPassword;
    }

    private void CopyPassword() => ShowNotice(Shell.CopyPassword(Password) ? "PasswordCopied" : "CopyFailed");

    private void CopyFile() => ShowNotice(Shell.CopyFile(_result!.OutputPath) ? "FileCopied" : "CopyFailed");

    private void ShowNotice(string? key)
    {
        _noticeKey = key;
        OnPropertyChanged(nameof(Notice));
    }

    private void ForgetInput()
    {
        _generatedPassword = null;
        Password = "";
        PasswordAgain = "";
        IsPasswordVisible = false;
        IsPasswordSaved = false;
        OutputPath = "";
        OnPropertyChanged(null);
    }

    protected override void OnFormShown()
    {
        AnalyzeSource(isRefresh: true);
        AnalyzeOutput(isRefresh: true);
    }

    private void AnalyzeSource(bool isRefresh = false)
    {
        string source = SourcePath;
        if (IsForm && IsFullPath(source))
        {
            _source.Start(token => Service.AnalyzeSourceAsync(source, token), isRefresh);
        }
        else
        {
            _source.Clear();
        }
    }

    private void AnalyzeOutput(bool isRefresh = false)
    {
        (string source, string output) = (SourcePath, OutputPath);
        if (IsForm && IsFullPath(source) && IsFullPath(output))
        {
            _output.Start(
                async token => await Service.AnalyzeOutputAsync(source, await ResolveOutputAsync(output).WaitAsync(token), token),
                isRefresh);
        }
        else
        {
            _output.Clear();
        }
    }

    private void OnAnalysisChanged()
    {
        OnPropertyChanged(nameof(IsAnalyzing));
        OnPropertyChanged(nameof(AnalysisSummary));
        OnPropertyChanged(nameof(AnalysisDetails));
        OnPropertyChanged(nameof(SourceError));
        OnPropertyChanged(nameof(OutputError));
    }

    private static IEnumerable<string> GetDetails(SourceAnalysis analysis)
    {
        if (analysis.CloudOnlyFileCount > 0)
        {
            yield return Text.Format("AnalysisCloud", Text.Number(analysis.CloudOnlyFileCount), Text.Size(analysis.CloudOnlyBytes));
        }

        int links = analysis.Problems.Count(problem => problem.Reason == SourceProblemReason.Link);
        if (links > 0)
        {
            yield return Text.Format("AnalysisLinks", Text.Number(links));
        }

        if (analysis.Problems.Count > links)
        {
            yield return Text.Format("AnalysisProblems", Text.Number(analysis.Problems.Count - links));
        }
    }
}
