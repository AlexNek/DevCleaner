using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;
using Microsoft.Extensions.Logging;

namespace DevCleaner.UI.Services;

/// <summary>
/// Runs a discovery scan: profile/root guards, the incremental upsert of findings while scanning, and the
/// result status line. Owns the scan cancellation token; reads the running guard and writes the bound
/// scanning flag through the view model's <see cref="IMainRunContext"/>.
/// </summary>
public sealed class ScanRunCoordinator(
    ScanWorkflowHandler scanWorkflow,
    SessionRestoreCoordinator session,
    CleanupRunCoordinator cleanup,
    ProfileEditorViewModel profileEditor,
    FindingsViewModel findings,
    ScanWarningsViewModel warnings,
    OperationProgressViewModel progress,
    IDialogService dialogs,
    ILogger logger)
{
    private CancellationTokenSource? _scanCancellation;
    private IMainRunContext _context = null!;

    /// <summary>Binds the view model that owns the bound busy flags once it is constructed.</summary>
    public void Attach(IMainRunContext context) => _context = context;

    /// <summary>Cancels the running scan; the run's finally releases the shared cleanup controls.</summary>
    public void Cancel() => _scanCancellation?.Cancel();

    public async Task RunAsync()
    {
        if (_context.IsBusy || _context.IsClosing) return;

        // Reserve the run before the first off-thread step. The scan and the cleanup guard each other only through
        // IsBusy, and SaveCurrentAsync yields, so leaving the flag unset during the profile save would let a
        // cleanup start against the findings and the session this scan is about to reset.
        _context.IsScanning = true;
        _scanCancellation = new CancellationTokenSource();
        var scanStarted = false;
        try
        {
            var profile = await profileEditor.SaveCurrentAsync().ConfigureAwait(true);
            if (profile is null)
            {
                progress.StatusText = "Select or create a profile before scanning.";
                return;
            }

            if (profile.Roots.Count == 0)
            {
                progress.StatusText = "Add at least one root folder to the profile before scanning.";
                return;
            }

            if (_context.IsClosing)
            {
                // The close began while this scan's profile save was still in flight; starting a session now would
                // queue snapshots the window's final flush has no reason to wait for.
                return;
            }

            await StartRunAsync(profile).ConfigureAwait(true);
            scanStarted = true;
            var token = _scanCancellation!.Token;
            try
            {
                await RunScanAsync(profile, token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                progress.StatusText = "Scan cancelled.";
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Scan failed");
                progress.StatusText = $"Scan failed: {ex.Message}";
                dialogs.ShowMessage("Scan failed", ex.Message);
            }
        }
        finally
        {
            // The reservation, the cancellation and (once BeginScan ran) the progress state must come back on
            // every exit — including a fault out of the profile save or the session reset, where the scan body
            // itself never gets a chance to release them.
            if (scanStarted) progress.EndScan();
            ReleaseReservedRun();
        }
    }

    private async Task StartRunAsync(Profile profile)
    {
        // The run slot and the cancellation were taken by RunAsync before its first await, so a cancel request
        // made while the session is being reset still reaches the scan.
        warnings.Clear();
        cleanup.ClearPausedForLater();
        findings.SetFindings([]);
        await session.BeginSessionForAsync(profile).ConfigureAwait(true);
        progress.BeginScan();
    }

    /// <summary>Releases the bound scanning flag and the cancellation the reserved run was started with.</summary>
    private void ReleaseReservedRun()
    {
        _context.IsScanning = false;
        _scanCancellation?.Dispose();
        _scanCancellation = null;
    }

    private async Task RunScanAsync(Profile profile, CancellationToken token)
    {
        var findingProgress = ProgressFactory.Create<Finding>(finding =>
        {
            if (_context.IsScanning) findings.UpsertFinding(finding);
        });
        var scanProgress = ProgressFactory.Create<ScanProgress>(item =>
        {
            if (_context.IsScanning) progress.ApplyScanProgress(item);
        });
        var result = await Task.Run(
            () => scanWorkflow.ScanAsync(profile, session.Settings, findingProgress, scanProgress, token),
            token).ConfigureAwait(true);
        findings.SetFindings(result.Findings);
        warnings.Populate(result);
        session.RecordElapsed(result.Elapsed);
        session.Save();
        progress.StatusText = BuildStatus(result);
    }

    private static string BuildStatus(ScanResult result)
    {
        var eligible = result.Findings.Count(finding => finding.IsEligibleForBulkSelection);
        var duration = DisplayFormat.Duration(result.Elapsed);
        return result.WasCancelled
            ? $"Scan cancelled after {duration}: {result.Findings.Count} findings, {eligible} with a Recycle Bin or Archive suggestion."
            : $"Scan complete in {duration}: {result.Findings.Count} findings, {eligible} with a Recycle Bin or Archive suggestion. Review each finding before deciding.";
    }
}
