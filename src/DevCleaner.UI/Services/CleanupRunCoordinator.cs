using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;
using Microsoft.Extensions.Logging;

namespace DevCleaner.UI.Services;

/// <summary>
/// Runs a cleanup: confirmation, the item-by-item execution over the pause gate, the paused-for-later
/// hand-off, and the cancel / toggle-pause / stop-for-close controls. Owns the cleanup cancellation,
/// pause gate, completion source and paused-for-later flag; relays the bound busy flags through the
/// view model's <see cref="IMainRunContext"/>.
/// </summary>
public sealed class CleanupRunCoordinator(
    CleanupHandler cleanupHandler,
    SessionRestoreCoordinator session,
    ProfileEditorViewModel profileEditor,
    FindingsViewModel findings,
    HistoryViewModel history,
    OperationProgressViewModel progress,
    IDialogService dialogs,
    ILogger logger)
{
    private CancellationTokenSource? _cleanupCancellation;
    private PauseGate? _cleanupPause;
    private TaskCompletionSource<bool>? _cleanupCompletion;
    private Task _activeRun = Task.CompletedTask;
    private IMainRunContext _context = null!;

    /// <summary>True when marked findings were left for a later run, read by the cleanup command label.</summary>
    public bool PausedForLater { get; private set; }

    /// <summary>Binds the view model that owns the bound busy flags once it is constructed.</summary>
    public void Attach(IMainRunContext context) => _context = context;

    /// <summary>Clears the paused-for-later marker when a scan starts or every mark is undone.</summary>
    public void ClearPausedForLater() => PausedForLater = false;

    /// <summary>Records the paused-for-later result a restored session carried.</summary>
    public void ReportRestoredPaused(bool pausedForLater) => PausedForLater = pausedForLater;

    public Task RunAsync()
    {
        if (_context.IsBusy || _context.IsClosing) return Task.CompletedTask;

        var run = RunCoreAsync();
        _activeRun = run;
        return run;
    }

    private async Task RunCoreAsync()
    {
        // Reserve the run before the first off-thread step, the way ScanRunCoordinator reserves its own. IsBusy is
        // the only mutual exclusion between the two runs, SaveCurrentAsync yields, and the confirmation below runs
        // a nested message frame, so leaving the guard free across them let a scan clear the findings, delete the
        // session file and then have this cleanup write its own older snapshot back over the scan's result.
        _context.IsCleanupPending = true;
        // The reservation belongs to this method only until the run itself takes it over inside ExecuteAsync. Without
        // the guard below, an exception out of the profile save, the confirmation build or the confirmation dialog
        // left IsCleanupPending set, and IsBusy then kept every later scan and cleanup out forever.
        var handedOver = false;
        try
        {
            var profile = await profileEditor.SaveCurrentAsync().ConfigureAwait(true);
            if (_context.IsClosing)
            {
                // The close began while this run's profile save was still in flight; opening the confirmation now
                // would run a nested message frame against a window that is on its way out, so bail before the dialog.
                progress.StatusText = "Cleanup not started; the window is closing.";
                return;
            }

            if (profile is null)
            {
                progress.StatusText = "Select or create a profile before cleaning up.";
                return;
            }

            var targets = findings.GetFindings();
            var confirmation = cleanupHandler.BuildConfirmation(profile, session.Settings, targets);
            if (!confirmation.HasActions)
            {
                progress.StatusText = "Nothing is marked for cleanup. Mark findings as Move to Archive, Recycle Bin or Delete permanently first.";
                return;
            }

            var decision = PausedForLater && !confirmation.RequiresPermanentAcknowledgment
                ? new CleanupConfirmationResult(true, false)
                : dialogs.ConfirmCleanup(confirmation);
            if (!decision.Confirmed)
            {
                progress.StatusText = "Cleanup cancelled before any change was made.";
                return;
            }

            if (_context.IsClosing)
            {
                // The close began while this run's confirmation dialog was open: starting the execution now would
                // race the window's final flush instead of settling before it.
                progress.StatusText = "Cleanup not started; the window is closing.";
                return;
            }

            handedOver = true;
            await ExecuteAsync(new CleanupRequest
            {
                Profile = profile,
                Settings = session.Settings,
                Findings = targets,
                PermanentDeletionAcknowledged = decision.PermanentAcknowledged,
            }, confirmation).ConfigureAwait(true);
        }
        finally
        {
            if (!handedOver) ReleaseReservation();
        }
    }

    /// <summary>Releases the guard taken ahead of the profile save when the run turns out not to execute.</summary>
    private void ReleaseReservation() => _context.IsCleanupPending = false;

    private async Task ExecuteAsync(CleanupRequest request, CleanupConfirmation confirmation)
    {
        _context.IsCleaning = true;
        _context.IsCleanupPending = false;
        _context.IsCleanupPaused = false;
        progress.BeginCleanup(confirmation.ArchiveCount + confirmation.RecycleCount + confirmation.PermanentDeleteCount);
        _cleanupCancellation = new CancellationTokenSource();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cleanupCompletion = completion;
        using var pauseGate = new PauseGate();
        _cleanupPause = pauseGate;
        var token = _cleanupCancellation.Token;
        var reporter = ProgressFactory.Create<CleanupProgress>(item =>
        {
            if (_context.IsCleaning) progress.ApplyCleanupProgress(item);
        });
        var activity = ProgressFactory.Create<CleanupActivity>(item =>
        {
            if (_context.IsCleaning && !token.IsCancellationRequested) progress.ApplyCleanupActivity(item);
        });
        var gatePaused = ProgressFactory.Create<bool>(_ => OnCleanupGatePaused());
        pauseGate.Paused += () => gatePaused.Report(true);
        try
        {
            var result = await Task.Run(() => cleanupHandler.Execute(request, reporter, token, pauseGate, activity), token).ConfigureAwait(true);
            PausedForLater = result.WasPausedForLater;
            findings.SetFindings(result.Findings);
            await history.RefreshAsync().ConfigureAwait(true);
            session.Save();
            progress.StatusText = BuildResultStatus(result);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Cleanup failed");
            progress.StatusText = $"Cleanup failed: {ex.Message}";
            dialogs.ShowMessage("Cleanup failed", ex.Message);
        }
        finally
        {
            FinishRun(completion);
        }
    }

    private void FinishRun(TaskCompletionSource<bool> completion)
    {
        _cleanupPause = null;
        progress.EndCleanup();
        _context.IsCleaning = false;
        _context.IsCleanupPaused = false;
        _cleanupCancellation?.Dispose();
        _cleanupCancellation = null;
        if (ReferenceEquals(_cleanupCompletion, completion)) _cleanupCompletion = null;
        completion.TrySetResult(true);
    }

    private static string BuildResultStatus(CleanupResult result)
    {
        var run = result.RunId is null ? string.Empty : $" Run '{result.RunId}' recorded in local history.";
        return result.WasPausedForLater
            ? $"Cleanup paused: {result.RecycledCount} recycled, {result.MovedCount} archived, "
                + $"{result.RemovedCount} permanently deleted, {result.SkippedCount} skipped, {result.FailedCount} failed; "
                + $"{DisplayFormat.Bytes(result.ProcessedSizeBytes)} processed. Remaining marked findings stay ready for a later run."
                + run
            : $"Cleanup complete: {result.RecycledCount} recycled, {result.MovedCount} archived, "
                + $"{result.RemovedCount} permanently deleted, {result.SkippedCount} skipped, {result.FailedCount} failed, "
                + $"{result.CancelledCount} cancelled; {DisplayFormat.Bytes(result.ProcessedSizeBytes)} processed."
                + run;
    }

    public void Cancel()
    {
        if (_cleanupPause is not null)
        {
            _cleanupPause.Resume();
            _cleanupPause = null;
            _context.IsCleanupPaused = false;
        }

        _cleanupCancellation?.Cancel();
    }

    public void TogglePause()
    {
        if (_cleanupPause is null || _cleanupPause.IsStopRequested) return;
        if (_context.IsCleanupPaused)
        {
            _cleanupPause.Resume();
            _context.IsCleanupPaused = false;
            progress.MarkCleanupResumed();
        }
        else
        {
            _cleanupPause.Pause();
            _context.IsCleanupPaused = true;
            progress.MarkCleanupPausing();
        }
    }

    /// <summary>How long the close waits for a cleanup still awaiting its profile save before giving up on it.</summary>
    public static readonly TimeSpan PendingCloseDeadline = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Stops an active cleanup run after the current item without cancelling the remaining items: the
    /// processed items are saved to history and the session, the remaining marked findings stay ready for
    /// a later run, and the task completes when the run has wound down. A run still in its pending phase (the
    /// profile save ahead of the confirmation) is settled the same way, so the close never interrupts a run
    /// before its history and session state are written — bounded by <see cref="PendingCloseDeadline"/> so a
    /// save that never returns cannot wedge the window; the closing guard below stops the late completion
    /// from starting the execution.
    /// </summary>
    public async Task StopForCloseAsync()
    {
        var pauseGate = _cleanupPause;
        if (pauseGate is not null && _context.IsCleaning)
        {
            pauseGate.StopForLater();
            progress.MarkCleanupStopping();
        }

        var active = _activeRun;
        if (!active.IsCompleted && _context.IsCleanupPending && !_context.IsCleaning)
        {
            // Pending phase: bound the wait so a store that never returns does not keep the close from
            // finishing its session flush. Once the run has been handed to the executing phase the pause
            // gate above settles it, and we wait for the natural completion instead.
            var finished = await Task.WhenAny(active, Task.Delay(PendingCloseDeadline)).ConfigureAwait(true);
            if (finished != active)
            {
                // Observe any late fault so it does not surface as an unobserved task exception; the closing
                // guard in RunCoreAsync keeps the late save from starting the execution.
                _ = active.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                progress.StatusText = "Cleanup did not settle before close; abandoning the pending run.";
                return;
            }
        }

        try
        {
            await active.ConfigureAwait(true);
        }
        catch
        {
            // The run reports its own failure through the status line and a dialog; closing does not repeat it.
        }
    }

    private void OnCleanupGatePaused()
    {
        if (_context.IsCleaning && _context.IsCleanupPaused) progress.MarkCleanupPaused();
    }
}
