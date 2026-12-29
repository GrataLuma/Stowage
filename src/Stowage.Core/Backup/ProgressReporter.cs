using System.Diagnostics;

namespace Stowage.Core.Backup;

/// <summary>Limits how often progress is reported, so that it does not flood the user interface.</summary>
internal sealed class ProgressReporter
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    private readonly IProgress<BackupProgress>? _progress;
    private readonly BackupPhase _phase;
    private readonly long _total;
    private long _processed;
    private long _lastReport;

    /// <summary>Reports the start of the phase.</summary>
    public ProgressReporter(IProgress<BackupProgress>? progress, BackupPhase phase, long total)
    {
        _progress = progress;
        _phase = phase;
        _total = total;
        Report();
    }

    public string? CurrentItem { get; set; }

    public void Add(int bytes)
    {
        _processed += bytes;
        if (Stopwatch.GetElapsedTime(_lastReport) >= Interval)
        {
            Report();
        }
    }

    /// <summary>Reports the end of the phase.</summary>
    public void Finish()
    {
        _processed = _total;
        CurrentItem = null;
        Report();
    }

    private void Report()
    {
        _lastReport = Stopwatch.GetTimestamp();

        // A file can grow between the scan and its reading.
        _progress?.Report(new BackupProgress(_phase, Math.Min(_processed, _total), _total, CurrentItem));
    }
}
