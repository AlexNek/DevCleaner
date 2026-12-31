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
        if (_context.IsBusy) return;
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

        await StartRunAsync(profile).ConfigureAwait(true);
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
        finally
        {
            progress.EndScan();
            _context.IsScanning = false;
            _scanCancellation?.Dispose();
            _scanCancellation = null;
        }
    }

    private async Task StartRunAsync(Profile profile)
    {
        // Reserve the run slot and the cancellation before the first off-thread step so a cancel request made
        // while the session is being reset still reaches the scan.
        _context.IsScanning = true;
        _scanCancellation = new CancellationTokenSource();
        warnings.Clear();
        cleanup.ClearPausedForLater();
        findings.SetFindings([]);
        await session.BeginSessionForAsync(profile).ConfigureAwait(true);
        progress.BeginScan();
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
