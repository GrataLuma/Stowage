using System.Globalization;
using System.IO;
using Stowage.App.Infrastructure;
using Stowage.App.Localization;
using Stowage.Core.Age;
using Stowage.Core.Backup;

namespace Stowage.App.ViewModels;

public enum OperationState
{
    Form,
    Running,
    Finished,
}

/// <summary>What backup and restore have in common: a form, a running operation and its result.</summary>
public abstract class OperationViewModel : ObservableObject
{
    private OperationState _state;
    private CancellationTokenSource? _cancellation;
    private string _phaseKey = "PhasePreparing";
    private BackupProgress? _lastReport;
    private Func<string>? _message;
    private bool _isError;
    private bool _isPasswordRejected;

    protected OperationViewModel(IBackupService service, IShell shell)
    {
        Service = service;
        Shell = shell;
        StartCommand = new RelayCommand(() => Running = StartAsync(), () => Requirement is null);
        CancelCommand = new RelayCommand(Cancel, () => _cancellation is { IsCancellationRequested: false });
        AgainCommand = new RelayCommand(() => State = OperationState.Form);
    }

    public RelayCommand StartCommand { get; }

    public RelayCommand CancelCommand { get; }

    /// <summary>Returns from the result to the form.</summary>
    public RelayCommand AgainCommand { get; }

    public OperationState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsForm));
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(IsFinished));
                if (IsForm)
                {
                    OnFormShown();
                }
            }
        }
    }

    public bool IsForm => State == OperationState.Form;

    public bool IsRunning => State == OperationState.Running;

    public bool IsFinished => State == OperationState.Finished;

    /// <summary>The first thing that the user still has to do before the start, or null.</summary>
    public abstract string? Requirement { get; }

    public string Phase => Text.Get(_phaseKey);

    /// <summary>The result is verified in a second phase.</summary>
    public virtual bool HasTwoPhases => false;

    public bool IsSecondPhase => _lastReport is { Phase: BackupPhase.Verifying };

    /// <summary>Progress of the current phase from 0 to 1.</summary>
    public double Progress => _lastReport is { BytesTotal: > 0 } report ? (double)report.BytesProcessed / report.BytesTotal : 0;

    /// <summary>Shows 100 % only at the end.</summary>
    public string Percent => (Math.Floor(Progress * 100) / 100).ToString("P0", CultureInfo.CurrentCulture);

    /// <summary>Also at the start of each phase, because deriving the key from the password takes a while.</summary>
    public bool IsIndeterminate => _lastReport is not { BytesProcessed: > 0 } || _cancellation is { IsCancellationRequested: true };

    public string ProgressText => _lastReport is { } report
        ? Text.Format("ProgressBytes", Text.Size(report.BytesProcessed), Text.Size(report.BytesTotal))
        : "";

    public string? CurrentItem => _lastReport?.CurrentItem;

    /// <summary>An error or information about the last operation.</summary>
    public string? Message => _message?.Invoke();

    public bool IsError
    {
        get => _isError;
        private set => SetProperty(ref _isError, value);
    }

    /// <summary>The last operation failed because of the password.</summary>
    public bool IsPasswordRejected
    {
        get => _isPasswordRejected;
        private set => SetProperty(ref _isPasswordRejected, value);
    }

    /// <summary>The last started operation. Never fails, because errors are shown in <see cref="Message"/>.</summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    protected IBackupService Service { get; }

    protected IShell Shell { get; }

    public void Cancel()
    {
        if (_cancellation is { IsCancellationRequested: false } cancellation)
        {
            cancellation.Cancel();
            ShowProgress("PhaseCancelling", _lastReport);
            CancelCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Call after the language has changed. All texts are created when they are read.</summary>
    public void RefreshTexts() => OnPropertyChanged(null);

    internal abstract Task StartAsync();

    protected static bool IsFullPath(string path) => path.Length > 0 && Path.IsPathFullyQualified(path);

    /// <summary>Removes the quotes that "Copy as path" in Explorer adds.</summary>
    protected static string CleanPath(string path) => path.Trim().Trim('"');

    /// <summary>Called when the form is shown again. Files may have changed in the meantime.</summary>
    protected abstract void OnFormShown();

    protected void OnFormChanged()
    {
        OnPropertyChanged(nameof(Requirement));
        StartCommand.RaiseCanExecuteChanged();
    }

    protected void ShowMessage(Func<string>? message, bool isError = false)
    {
        IsError = isError;
        IsPasswordRejected = false;
        _message = message;
        OnPropertyChanged(nameof(Message));
    }

    protected async Task RunAsync(Func<IProgress<BackupProgress>, CancellationToken, Task> operation, string cancelledKey)
    {
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        ShowMessage(null);
        ShowProgress("PhasePreparing", null);
        State = OperationState.Running;
        CancelCommand.RaiseCanExecuteChanged();
        try
        {
            // Reports arrive with a delay, so ignore those that belong to an operation that has already ended.
            var progress = new Progress<BackupProgress>(report =>
            {
                if (_cancellation == cancellation && !cancellation.IsCancellationRequested)
                {
                    ShowProgress("Phase" + report.Phase, report);
                }
            });
            await operation(progress, cancellation.Token);
            State = OperationState.Finished;
        }
        catch (OperationCanceledException)
        {
            ShowMessage(() => Text.Get(cancelledKey));
            State = OperationState.Form;
        }
        catch (Exception exception)
        {
            ShowMessage(() => ErrorText.For(exception), isError: true);
            IsPasswordRejected = exception is AgeException { Error: AgeError.WrongPassphraseOrDamagedHeader };
            State = OperationState.Form;
        }
        finally
        {
            _cancellation = null;
        }
    }

    private void ShowProgress(string phaseKey, BackupProgress? report)
    {
        _lastReport = report;
        OnPropertyChanged(nameof(IsSecondPhase));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(Percent));
        OnPropertyChanged(nameof(IsIndeterminate));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(CurrentItem));
        if (phaseKey != _phaseKey)
        {
            // Screen readers read each change.
            _phaseKey = phaseKey;
            OnPropertyChanged(nameof(Phase));
        }
    }
}
