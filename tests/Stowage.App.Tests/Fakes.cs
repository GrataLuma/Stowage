using Stowage.App.Infrastructure;
using Stowage.Core.Backup;

namespace Stowage.App.Tests;

internal sealed class FakeShell : IShell
{
    public string? Picked { get; set; }

    public string? SuggestedName { get; private set; }

    public Queue<SkipAnswer> Answers { get; } = new();

    public List<string> Actions { get; } = [];

    public string? PickFolder(string title) => Picked;

    public string? PickFile(string title, string? filter) => Picked;

    public string? PickNewFile(string title, string suggestedName, string filter)
    {
        SuggestedName = suggestedName;
        return Picked;
    }

    public Task<SkipAnswer> AskToSkipAsync(SourceProblem problem) => Task.FromResult(Answers.Dequeue());

    public void ShowInFolder(string path) => Actions.Add("show " + path);

    public void OpenFolder(string path) => Actions.Add("open " + path);

    public bool CopyFile(string path)
    {
        Actions.Add("copy " + path);
        return true;
    }

    public bool CopyPassword(string password)
    {
        Actions.Add("copy password");
        return true;
    }

    public void PrintPassword(string password) => Actions.Add("print password");
}

internal sealed class FakeBackupService : IBackupService
{
    public Func<Func<SourceProblem, CancellationToken, Task<bool>>, CancellationToken, Task<BackupResult>> Create { get; set; } =
        (_, _) => Task.FromResult(new BackupResult("out", 2048, 3, 1, 1000, []));

    public BackupProgress? Report { get; set; }

    public Func<string, SourceAnalysis> AnalyzeSource { get; set; } = _ => new SourceAnalysis(3, 1, 1000, 2048, 0, 0, []);

    public Func<OutputAnalysis> AnalyzeOutput { get; set; } = () => new OutputAnalysis(null, null);

    public Func<long> GetBackupSize { get; set; } = () => 2048;

    public Func<CancellationToken, Task<RestoreResult>> Restore { get; set; } =
        _ => Task.FromResult(new RestoreResult("restored", 3, 1, 1000));

    public (string Source, string Output, string Password)? Created { get; private set; }

    public Task<SourceAnalysis> AnalyzeSourceAsync(string sourcePath, CancellationToken cancellationToken) =>
        Task.Run(() => AnalyzeSource(sourcePath), cancellationToken);

    public Task<OutputAnalysis> AnalyzeOutputAsync(string sourcePath, string outputPath, CancellationToken cancellationToken) =>
        Task.Run(AnalyzeOutput, cancellationToken);

    public Task<long> GetBackupSizeAsync(string backupPath, CancellationToken cancellationToken) =>
        Task.Run(GetBackupSize, cancellationToken);

    public Task<BackupResult> CreateAsync(
        string sourcePath, string outputPath, string password, Func<SourceProblem, CancellationToken, Task<bool>>? confirmSkip,
        IProgress<BackupProgress>? progress, CancellationToken cancellationToken)
    {
        Created = (sourcePath, outputPath, password);
        if (Report is not null)
        {
            progress!.Report(Report);
        }

        return Create(confirmSkip!, cancellationToken);
    }

    public Task<RestoreResult> RestoreAsync(
        string backupPath, string targetDirectory, string password, IProgress<BackupProgress>? progress, CancellationToken cancellationToken) =>
        Restore(cancellationToken);
}
