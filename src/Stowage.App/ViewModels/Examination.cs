namespace Stowage.App.ViewModels;

/// <summary>Examines something in the background, because a drive can take many seconds to answer.</summary>
internal sealed class Examination<T>(Action onChanged)
{
    private static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(300);

    private CancellationTokenSource? _cancellation;

    /// <summary>It takes a while and there is nothing to show yet.</summary>
    public bool IsRunning { get; private set; }

    public T? Result { get; private set; }

    public Exception? Error { get; private set; }

    /// <summary>The last started examination. Never fails.</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Replaces the previous examination.</summary>
    /// <param name="isRefresh">
    /// The subject is the same, so the last result stays until the new one is known. Otherwise the start is
    /// delayed, so that nothing starts for every typed character.
    /// </param>
    public void Start(Func<CancellationToken, Task<T>> examine, bool isRefresh)
    {
        if (isRefresh)
        {
            Stop();
        }
        else
        {
            Clear();
        }

        _cancellation = new CancellationTokenSource();
        Completion = RunAsync(examine, isRefresh ? TimeSpan.Zero : TypingDelay, _cancellation.Token);
    }

    /// <summary>Keeps the last result.</summary>
    public void Stop()
    {
        _cancellation?.Cancel();
        IsRunning = false;
    }

    public void Clear()
    {
        Stop();
        Show(default, null);
    }

    private async Task RunAsync(Func<CancellationToken, Task<T>> examine, TimeSpan delay, CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, token);
            if (Result is null && Error is null)
            {
                IsRunning = true;
                onChanged();
            }

            T result = await examine(token);
            if (!token.IsCancellationRequested)
            {
                Show(result, null);
            }
        }
        catch (Exception exception)
        {
            if (!token.IsCancellationRequested)
            {
                Show(default, exception);
            }
        }
    }

    private void Show(T? result, Exception? error)
    {
        IsRunning = false;
        Result = result;
        Error = error;
        onChanged();
    }
}
