using System.Globalization;
using System.IO;
using Stowage.App.Infrastructure;
using Stowage.App.Localization;
using Stowage.App.ViewModels;
using Stowage.Core.Backup;

namespace Stowage.App.Tests;

public class BackupViewModelTests
{
    private const string Password = "long enough password";

    private readonly FakeBackupService _service = new();
    private readonly FakeShell _shell = new();
    private readonly BackupViewModel _backup;

    public BackupViewModelTests() => _backup = new BackupViewModel(_service, _shell);

    [Fact]
    public void AsksForMissingInputStepByStep()
    {
        Assert.Equal(Text.Get("NeedSource"), _backup.Requirement);
        _backup.SourcePath = "relative path";
        Assert.Equal(Text.Get("NeedSource"), _backup.Requirement);
        _backup.SourcePath = @"C:\data";
        Assert.Equal(Text.Get("NeedPassword"), _backup.Requirement);
        _backup.Password = "too short";
        Assert.Equal(Text.Format("NeedLongerPassword", 12), _backup.Requirement);
        _backup.Password = Password;
        _backup.PasswordAgain = Password + "x";
        Assert.Equal(Text.Get("NeedSamePasswords"), _backup.Requirement);
        _backup.PasswordAgain = Password;
        Assert.Equal(Text.Get("NeedOutput"), _backup.Requirement);
        Assert.False(_backup.StartCommand.CanExecute(null));
        _backup.OutputPath = @"C:\backup.tar.age";
        Assert.Null(_backup.Requirement);
        Assert.True(_backup.StartCommand.CanExecute(null));
    }

    [Fact]
    public void GeneratedPasswordMustBeSavedFirst()
    {
        Fill();
        _backup.GenerateCommand.Execute(null);

        Assert.True(_backup.IsPasswordGenerated);
        Assert.True(_backup.IsPasswordVisible);
        Assert.Equal(Text.Get("NeedPasswordSaved"), _backup.Requirement);
        _backup.IsPasswordSaved = true;
        Assert.Null(_backup.Requirement);

        // Another password needs a new confirmation.
        _backup.GenerateCommand.Execute(null);
        Assert.Equal(Text.Get("NeedPasswordSaved"), _backup.Requirement);

        // A changed password is no longer the generated one, so it has to be repeated.
        _backup.Password += "x";
        Assert.False(_backup.IsPasswordGenerated);
        Assert.Equal(Text.Get("NeedSamePasswords"), _backup.Requirement);
        _backup.PasswordAgain = _backup.Password;
        Assert.Null(_backup.Requirement);
    }

    [Fact]
    public async Task CompleteBackupShowsResultAndForgetsPassword()
    {
        Fill();

        await _backup.StartAsync();

        Assert.True(_backup.IsFinished);
        Assert.True(_backup.IsComplete);
        Assert.Equal(Text.Get("BackupComplete"), _backup.ResultTitle);
        Assert.Equal((@"C:\data", @"C:\backup.tar.age", Password), _service.Created);
        Assert.Equal(("", "", ""), (_backup.Password, _backup.PasswordAgain, _backup.OutputPath));
        _backup.ShowInFolderCommand.Execute(null);
        _backup.CopyFileCommand.Execute(null);
        Assert.Equal(["show out", "copy out"], _shell.Actions);
        _backup.AgainCommand.Execute(null);
        Assert.True(_backup.IsForm);
    }

    [Fact]
    public async Task IncompleteBackupIsNeverPresentedAsComplete()
    {
        var link = new SourceProblem(@"C:\data\link", SourceProblemReason.Link, "");
        _service.Create = (_, _) => Task.FromResult(new BackupResult("out", 1, 1, 1, 1, [link]));
        Fill();

        await _backup.StartAsync();

        Assert.False(_backup.IsComplete);
        Assert.Equal(Text.Get("BackupIncomplete"), _backup.ResultTitle);
        Assert.Equal(new SkippedItem(link.Path, Text.Get("ReasonLink")), Assert.Single(_backup.Skipped));
    }

    [Theory]
    [InlineData(new[] { SkipAnswer.Skip, SkipAnswer.CancelBackup }, new[] { true, false, })]
    [InlineData(new[] { SkipAnswer.SkipAll }, new[] { true, true, true })]
    public async Task AsksAboutEachProblemUntilToldOtherwise(SkipAnswer[] answers, bool[] expected)
    {
        var decisions = new List<bool>();
        _service.Create = async (confirm, token) =>
        {
            foreach (bool _ in expected)
            {
                decisions.Add(await confirm(new SourceProblem("x", SourceProblemReason.Unreadable, ""), token));
            }

            return new BackupResult("out", 1, 1, 1, 1, []);
        };
        Array.ForEach(answers, _shell.Answers.Enqueue);
        Fill();

        await _backup.StartAsync();

        Assert.Equal(expected, decisions);
        Assert.Empty(_shell.Answers);
    }

    [Fact]
    public async Task FailureKeepsFormSoThatUserCanTryAgain()
    {
        _service.Create = (_, _) => throw new BackupException(BackupError.SourceChanged, "", @"C:\data\file");
        Fill();

        await _backup.StartAsync();

        Assert.True(_backup.IsForm);
        Assert.True(_backup.IsError);
        Assert.Contains(Text.Get("ErrorSourceChanged"), _backup.Message);
        Assert.Contains(@"C:\data\file", _backup.Message);
        Assert.Equal(Password, _backup.Password);
        Assert.True(_backup.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task CancelReturnsToFormWithoutError()
    {
        _service.Create = async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        };
        Fill();

        Task running = _backup.StartAsync();
        Assert.True(_backup.IsRunning);
        Assert.True(_backup.CancelCommand.CanExecute(null));
        _backup.CancelCommand.Execute(null);
        Assert.False(_backup.CancelCommand.CanExecute(null));
        await running;

        Assert.True(_backup.IsForm);
        Assert.False(_backup.IsError);
        Assert.Equal(Text.Get("BackupCancelled"), _backup.Message);
    }

    [Theory]
    [InlineData(@"E:\my backup")]
    [InlineData(@"E:\my backup.age")]
    [InlineData(@"E:\my backup.tar.age")]
    public void SuggestedNameDoesNotRevealContent(string picked)
    {
        _backup.SourcePath = @"C:\secret project";
        _shell.Picked = picked;

        _backup.ChooseOutputCommand.Execute(null);

        Assert.Matches(@"^backup-\d{4}-\d\d-\d\d-\d{4}\.tar\.age$", _shell.SuggestedName);
        Assert.Equal(@"E:\my backup.tar.age", _backup.OutputPath);
    }

    [Fact]
    public async Task TypedFolderGetsSuggestedFileName()
    {
        Fill();
        _backup.OutputPath = $"\"{Path.GetTempPath()}\"";

        await _backup.StartAsync();

        Assert.StartsWith(Path.Combine(Path.GetTempPath(), "backup-"), _service.Created!.Value.Output);
    }

    [Fact]
    public async Task SourceIsCountedBeforeOutputIsSelected()
    {
        int count = 0;
        _service.AnalyzeSource = _ => new SourceAnalysis(++count, 2, 5000, 6000, 0, 0, []);
        _backup.SourcePath = @"C:\data";
        await _backup.Analysis;
        Assert.Equal(Text.Format("AnalysisSummary", 1, 2, Text.Size(5000)), _backup.AnalysisSummary);
        Assert.Null(_backup.OutputError);

        // Another place for the backup does not change the source.
        _service.AnalyzeOutput = () => new OutputAnalysis(100, null);
        _backup.OutputPath = @"C:\backup.tar.age";
        Assert.NotNull(_backup.AnalysisSummary);
        await _backup.Analysis;
        Assert.Equal(1, count);
        Assert.Equal(Text.Format("AnalysisSpace", Text.Size(6000), Text.Size(100)), _backup.OutputError);

        // The files may have changed during the backup.
        Fill();
        await _backup.StartAsync();
        _backup.AgainCommand.Execute(null);
        await _backup.Analysis;
        Assert.Equal("", _backup.OutputPath);
        Assert.Equal(Text.Format("AnalysisSummary", 2, 2, Text.Size(5000)), _backup.AnalysisSummary);

        _backup.SourcePath = "";
        Assert.Null(_backup.AnalysisSummary);
    }

    [Fact]
    public async Task LateResultForPreviousSourceIsIgnored()
    {
        using var isRunning = new SemaphoreSlim(0);
        using var finish = new ManualResetEventSlim();
        _service.AnalyzeSource = path =>
        {
            if (path == @"C:\slow")
            {
                isRunning.Release();
                finish.Wait();
                return new SourceAnalysis(99, 0, 0, 0, 0, 0, []);
            }

            return new SourceAnalysis(1, 0, 0, 0, 0, 0, []);
        };
        _backup.SourcePath = @"C:\slow";
        Task slow = _backup.Analysis;
        await isRunning.WaitAsync();
        Assert.True(_backup.IsAnalyzing);
        Assert.Equal(Text.Get("AnalysisRunning"), _backup.AnalysisSummary);

        _backup.SourcePath = @"C:\data";
        Assert.False(_backup.IsAnalyzing);
        await _backup.Analysis;
        finish.Set();
        await slow;

        Assert.Equal(Text.Format("AnalysisSummary", 1, 0, Text.Size(0)), _backup.AnalysisSummary);
    }

    [Fact]
    public async Task AnalysisWarnsInAdvance()
    {
        _service.AnalyzeSource = _ => new SourceAnalysis(5, 2, 5000, 6000, 2, 3000,
            [new SourceProblem("a", SourceProblemReason.Link, ""), new SourceProblem("b", SourceProblemReason.Unreadable, "")]);
        _service.AnalyzeOutput = () => new OutputAnalysis(100, null);
        Fill();
        await _backup.Analysis;

        Assert.Equal(Text.Format("AnalysisSummary", 5, 2, Text.Size(5000)), _backup.AnalysisSummary);
        Assert.Contains(Text.Format("AnalysisCloud", 2, Text.Size(3000)), _backup.AnalysisDetails);
        Assert.Contains(Text.Format("AnalysisLinks", 1), _backup.AnalysisDetails);
        Assert.Contains(Text.Format("AnalysisProblems", 1), _backup.AnalysisDetails);
        Assert.Equal(Text.Format("AnalysisSpace", Text.Size(6000), Text.Size(100)), _backup.OutputError);
        Assert.Null(_backup.SourceError);

        _service.AnalyzeOutput = () => new OutputAnalysis(100_000, 4000);
        _backup.OutputPath = @"C:\fat32.age";
        await _backup.Analysis;
        Assert.Equal(Text.Format("AnalysisFileLimit", Text.Size(6000)), _backup.OutputError);

        _service.AnalyzeOutput = () => throw new BackupException(BackupError.OutputExists, "");
        _backup.OutputPath = @"C:\other.age";
        await _backup.Analysis;
        Assert.NotNull(_backup.AnalysisSummary);
        Assert.Equal(Text.Get("ErrorOutputExists"), _backup.OutputError);

        // A problem with the source is shown at the source.
        _service.AnalyzeSource = _ => throw new BackupException(BackupError.SourceNotFound, "");
        _service.AnalyzeOutput = () => new OutputAnalysis(100, null);
        _backup.SourcePath = @"C:\missing";
        await _backup.Analysis;
        Assert.Equal(Text.Get("ErrorSourceNotFound"), _backup.SourceError);
        Assert.Null(_backup.AnalysisSummary);
        Assert.Null(_backup.OutputError);
    }

    [Theory]
    [InlineData(BackupPhase.Encrypting, false)]
    [InlineData(BackupPhase.Verifying, true)]
    public async Task ProgressBelongsToOneOfTwoPhases(BackupPhase phase, bool isSecond)
    {
        _service.Create = async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        };
        _service.Report = new BackupProgress(phase, 1999, 2000, "file");
        Fill();
        var reported = new TaskCompletionSource();
        _backup.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(_backup.Phase) && _backup.Phase == Text.Get("Phase" + phase))
            {
                reported.TrySetResult();
            }
        };

        Task running = _backup.StartAsync();
        await reported.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(_backup.HasTwoPhases);
        Assert.Equal(isSecond, _backup.IsSecondPhase);

        // Rounding must not promise the end too early.
        Assert.Contains("99", _backup.Percent);
        _backup.Cancel();
        await running;
    }

    [Fact]
    public async Task LanguageCanChangeAtAnyTime()
    {
        CultureInfo previous = Text.Culture;
        var finish = new TaskCompletionSource<BackupResult>();
        _service.Create = (_, _) => finish.Task;
        int analyses = 0;
        Func<string, SourceAnalysis> analyze = _service.AnalyzeSource;
        _service.AnalyzeSource = path =>
        {
            analyses++;
            return analyze(path);
        };
        try
        {
            ChangeLanguage("en");
            Fill();
            await _backup.Analysis;
            Assert.StartsWith("Files: 3", _backup.AnalysisSummary);
            _backup.Drop(["a", "b"]);

            ChangeLanguage("de");
            Assert.StartsWith("Dateien: 3", _backup.AnalysisSummary);
            Assert.StartsWith("Es kann", _backup.Message);
            Assert.Equal((@"C:\data", Password), (_backup.SourcePath, _backup.Password));
            Assert.Equal(1, analyses);

            Task running = _backup.StartAsync();
            Assert.Equal("Vorbereitung…", _backup.Phase);
            ChangeLanguage("en");
            Assert.True(_backup.IsRunning);
            Assert.Equal("Preparing…", _backup.Phase);

            finish.SetException(new BackupException(BackupError.NotEnoughSpace, ""));
            await running;
            Assert.StartsWith("There is not enough", _backup.Message);
            ChangeLanguage("cs");
            Assert.StartsWith("Na disku není", _backup.Message);
        }
        finally
        {
            Text.Culture = previous;
        }

        void ChangeLanguage(string culture)
        {
            Text.Culture = CultureInfo.GetCultureInfo(culture);
            _backup.RefreshTexts();
        }
    }

    [Fact]
    public void OnlyOneItemCanBeDropped()
    {
        _backup.Drop([@"C:\a", @"C:\b"]);
        Assert.Equal(("", true), (_backup.SourcePath, _backup.IsError));

        _backup.Drop([@"C:\a"]);
        Assert.Equal((@"C:\a", null), (_backup.SourcePath, _backup.Message));
    }

    private void Fill()
    {
        _backup.SourcePath = @"C:\data";
        _backup.Password = Password;
        _backup.PasswordAgain = Password;
        _backup.OutputPath = @"C:\backup.tar.age";
    }
}
