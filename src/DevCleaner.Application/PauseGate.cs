namespace DevCleaner.Application;

/// <summary>
/// Cooperative pause gate for item-by-item cleanup runs: the run finishes the current item and
/// holds at the gate before the next one until it is resumed, cancelled or stopped for later.
/// </summary>
public sealed class PauseGate : IDisposable
{
    private readonly ManualResetEventSlim _resume = new(initialState: true);

    /// <summary>Raised when a run actually holds at the gate after the current item.</summary>
    public event Action? Paused;

    /// <summary>True while the run is held at the gate.</summary>
    public bool IsPaused => !_resume.IsSet;

    /// <summary>True when the run was asked to stop after the current item and leave the remaining items untouched.</summary>
    public bool IsStopRequested { get; private set; }

    /// <summary>Requests the run to hold before its next item.</summary>
    public void Pause()
    {
        if (IsStopRequested)
        {
            return;
        }

        _resume.Reset();
    }

    /// <summary>Lets a held run continue with its next item.</summary>
    public void Resume()
    {
        _resume.Set();
    }

    /// <summary>
    /// Stops the run after the current item: a held run is released and the run leaves the
    /// remaining items unprocessed instead of cancelling them, so they stay ready for a later run.
    /// </summary>
    public void StopForLater()
    {
        IsStopRequested = true;
        _resume.Set();
    }

    /// <summary>
    /// Waits while paused; returns immediately when not paused.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancellation was requested while paused.</exception>
    public void WaitUntilResumed(CancellationToken cancellationToken)
    {
        if (_resume.IsSet)
        {
            return;
        }

        Paused?.Invoke();
        _resume.Wait(cancellationToken);
    }

    /// <summary>Releases the underlying wait handle.</summary>
    public void Dispose()
    {
        _resume.Dispose();
    }
}
