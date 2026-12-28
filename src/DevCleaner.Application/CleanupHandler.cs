using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Application;

/// <summary>
/// Cleanup workflow: builds the single confirmation summary from explicit decisions, then
/// executes only those decisions after revalidating every target (root containment, exclusions,
/// protected content, reparse points and changes since scanning). Supports partial failure,
/// cancellation without undo and records every item in local history.
/// </summary>
public sealed class CleanupHandler
{
    private readonly IFileSystemEnumerator _fileSystem;
    private readonly IRecycleBin _recycleBin;
    private readonly IPermanentDeletionService _permanentDeletion;
    private readonly IArchiveService _archiveService;
    private readonly IHistoryStore _historyStore;
    private readonly IClock _clock;
    private readonly ArchiveHandler _archiveHandler;
    private readonly ILogger<CleanupHandler> _logger;

    public CleanupHandler(
        IFileSystemEnumerator fileSystem,
        IRecycleBin recycleBin,
        IPermanentDeletionService permanentDeletion,
        IArchiveService archiveService,
        IHistoryStore historyStore,
        ISystemEnvironment environment,
        IClock clock,
        ILogger<CleanupHandler> logger)
    {
        _fileSystem = fileSystem;
        _recycleBin = recycleBin;
        _permanentDeletion = permanentDeletion;
        _archiveService = archiveService;
        _historyStore = historyStore;
        _clock = clock;
        _logger = logger;
        _archiveHandler = new ArchiveHandler(environment);
    }

    /// <summary>Builds the confirmation summary for the current explicit decisions.</summary>
    public CleanupConfirmation BuildConfirmation(Profile profile, UserSettings settings, IReadOnlyList<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(findings);

        var plan = CleanupPlanner.Plan(findings);
        var plannedDecisions = PlannedDecisions(plan);
        var outer = plan.Where(action => action.CoveredByOuterPath is null).Select(action => action.Finding).ToList();
        var archiveDirectory = ArchiveHandler.ResolveArchiveDirectory(profile, settings);
        var archiveValidation = ArchiveHandler.ValidateLocation(profile, settings);
        var archiveFindings = outer.Where(finding => finding.Decision == CleanupDecision.Archive).ToList();
        var rootPaths = archiveFindings.Select(finding => finding.RootPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var warnings = outer
            .SelectMany(finding => finding.Warnings)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (!string.IsNullOrWhiteSpace(archiveValidation))
        {
            warnings.Add($"Archive directory refused: {archiveValidation}");
        }

        return new CleanupConfirmation
        {
            ArchiveCount = plannedDecisions.Count(decision => decision == CleanupDecision.Archive),
            RecycleCount = plannedDecisions.Count(decision => decision == CleanupDecision.Recycle),
            PermanentDeleteCount = plannedDecisions.Count(decision => decision == CleanupDecision.DeletePermanently),
            CoveredNestedCount = plan.Count(action => action.CoveredByOuterPath is not null),
            TotalSizeBytes = outer.Sum(finding => finding.SizeBytes ?? 0),
            ArchiveDirectory = archiveDirectory,
            ArchiveValidationError = archiveValidation,
            SpaceNote = archiveFindings.Count > 0 ? _archiveHandler.DescribeSpaceImpact(archiveDirectory, rootPaths) : null,
            RequiresPermanentAcknowledgment = outer.Any(finding => finding.Decision == CleanupDecision.DeletePermanently),
            Warnings = warnings,
        };
    }

    /// <summary>
    /// Resolves the action that handles each planned finding: a nested finding covered by an
    /// outer folder is handled with that folder, so it counts toward the outer folder's action.
    /// </summary>
    private static IReadOnlyList<CleanupDecision> PlannedDecisions(IReadOnlyList<PlannedAction> plan)
    {
        var decisions = new List<CleanupDecision>(plan.Count);
        var outerDecisions = new Dictionary<string, CleanupDecision>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in plan)
        {
            var decision = action.CoveredByOuterPath is not null
                && outerDecisions.TryGetValue(action.CoveredByOuterPath, out var outerDecision)
                    ? outerDecision
                    : action.Finding.Decision;
            if (action.CoveredByOuterPath is null)
            {
                outerDecisions[action.Finding.Path] = decision;
            }

            decisions.Add(decision);
        }

        return decisions;
    }

    /// <summary>
    /// Executes the explicit decisions. Nothing happens without an act decision; every acted-on,
    /// skipped, failed or cancelled item is recorded in local history. With a pause gate the run
    /// finishes the current item and waits at the gate between items until resumed or cancelled;
    /// a gate stopped for later ends the run after the current item and leaves the remaining items
    /// untouched. Findings cancelled before processing keep their pre-run state so the remaining
    /// marked items stay actionable for a later run without rescanning. An optional activity
    /// callback reports each item before it is processed and its running counts while it is recycled.
    /// </summary>
    public CleanupResult Execute(
        CleanupRequest request,
        IProgress<CleanupProgress>? progress,
        CancellationToken cancellationToken,
        PauseGate? pauseGate = null,
        IProgress<CleanupActivity>? activity = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = CleanupPlanner.Plan(request.Findings);
        if (plan.Count == 0)
        {
            return new CleanupResult { Findings = request.Findings };
        }

        var startedUtc = _clock.UtcNow;
        var runId = $"run-{startedUtc:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}";
        var archiveDirectory = ArchiveHandler.ResolveArchiveDirectory(request.Profile, request.Settings);
        var records = new List<HistoryEntry>(plan.Count);
        var updatedByPath = new Dictionary<string, Finding>(StringComparer.OrdinalIgnoreCase);
        var processed = 0;
        var wasCancelled = false;
        var pausedForLater = false;

        foreach (var action in plan)
        {
            if (!wasCancelled && pauseGate is not null)
            {
                if (!WaitUntilResumed(pauseGate, cancellationToken))
                {
                    wasCancelled = true;
                }
                else if (pauseGate.IsStopRequested)
                {
                    pausedForLater = true;
                    break;
                }
            }

            var current = processed + 1;
            IProgress<RecycleProgress>? recycleProgress = null;
            if (activity is not null && !wasCancelled && !cancellationToken.IsCancellationRequested)
            {
                var path = action.Finding.Path;
                recycleProgress = new DelegateProgress<RecycleProgress>(value => activity.Report(
                    new CleanupActivity(current, plan.Count, path, CleanupItemStage.Recycling, value.WorkDone, value.WorkTotal)));
                activity.Report(new CleanupActivity(current, plan.Count, path, CleanupItemStage.Started));
            }

            var record = ExecuteItem(action, request, archiveDirectory, wasCancelled, cancellationToken, recycleProgress);
            if (record.Entry.Outcome == ActionOutcome.Cancelled)
            {
                wasCancelled = true;
            }

            records.Add(record.Entry);
            updatedByPath[action.Finding.Path] = record.Finding;
            processed++;
            progress?.Report(new CleanupProgress(
                processed,
                plan.Count,
                action.Finding.Path,
                record.Entry.Outcome,
                record.Entry.FailureReason));
        }

        var completedUtc = _clock.UtcNow;
        var recordedRun = records.Count > 0;
        if (recordedRun)
        {
            var run = new CleanupRunRecord
            {
                Id = runId,
                StartedUtc = startedUtc,
                CompletedUtc = completedUtc,
                ProfileName = request.Profile.Name,
                Entries = records,
            };
            _historyStore.AppendRun(run, request.Settings.HistoryRetentionRuns);
        }

        var updatedFindings = request.Findings
            .Select(finding => updatedByPath.TryGetValue(finding.Path, out var updated) ? updated : finding)
            .ToList();

        _logger.LogInformation(
            pausedForLater
                ? "Cleanup run {RunId} paused for later: {Entries} entries recorded"
                : "Cleanup run {RunId} completed: {Entries} entries recorded",
            runId,
            records.Count);

        return new CleanupResult
        {
            RunId = recordedRun ? runId : null,
            Entries = records,
            Findings = updatedFindings,
            WasCancelled = wasCancelled,
            WasPausedForLater = pausedForLater,
        };
    }

    private static bool WaitUntilResumed(PauseGate pauseGate, CancellationToken cancellationToken)
    {
        try
        {
            pauseGate.WaitUntilResumed(cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private ActionRecord ExecuteItem(
        PlannedAction action,
        CleanupRequest request,
        string? archiveDirectory,
        bool alreadyCancelled,
        CancellationToken cancellationToken,
        IProgress<RecycleProgress>? recycleProgress)
    {
        if (alreadyCancelled || cancellationToken.IsCancellationRequested)
        {
            return Cancelled(action.Finding, "Cancelled before processing.");
        }

        try
        {
            return ProcessOne(action, request, archiveDirectory, cancellationToken, recycleProgress);
        }
        catch (OperationCanceledException)
        {
            return Cancelled(action.Finding, "Cancelled before processing.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cleanup item failed for {Path}", action.Finding.Path);
            return Failed(action.Finding, ex.Message, action.Finding.SizeBytes ?? 0, action.Finding.FileCount ?? 0);
        }
    }

    private ActionRecord ProcessOne(
        PlannedAction action,
        CleanupRequest request,
        string? archiveDirectory,
        CancellationToken cancellationToken,
        IProgress<RecycleProgress>? recycleProgress)
    {
        var finding = action.Finding;
        if (action.CoveredByOuterPath is not null)
        {
            return Skipped(
                finding,
                $"Covered by the selected outer folder '{action.CoveredByOuterPath}'; nested finding not processed separately.");
        }

        var reason = Revalidate(finding, request.Profile, archiveDirectory, cancellationToken, out var measure);
        if (reason is not null)
        {
            return Skipped(finding, reason, measure);
        }

        var size = measure?.SizeBytes ?? finding.SizeBytes ?? 0;
        var fileCount = measure?.FileCount ?? finding.FileCount ?? 0;

        return finding.Decision switch
        {
            CleanupDecision.Archive => ExecuteArchive(finding, request.Profile, archiveDirectory, size, fileCount),
            CleanupDecision.Recycle => ExecuteRecycle(finding, size, fileCount, recycleProgress),
            CleanupDecision.DeletePermanently => ExecutePermanent(finding, request, size, fileCount),
            _ => Skipped(finding, "Decision does not allow an action.", measure),
        };
    }

    private string? Revalidate(
        Finding finding,
        Profile profile,
        string? archiveDirectory,
        CancellationToken cancellationToken,
        out DirectoryMeasure? measure)
    {
        measure = null;
        var unsafeReason = RootGuard.GetUnsafeTargetReason(finding.Path, finding.RootPath);
        if (unsafeReason is not null)
        {
            return unsafeReason;
        }

        if (ExclusionMatcher.IsExcluded(finding.Path, finding.RootPath, profile.Exclusions, archiveDirectory))
        {
            return "Candidate is excluded and was skipped.";
        }

        if (!_fileSystem.DirectoryExists(finding.Path))
        {
            return "Candidate no longer exists; skipped.";
        }

        var current = _fileSystem.VerifyDirectory(
            finding.Path,
            ProtectedContentPolicy.CheckFor(finding, profile.ProtectionLevel),
            cancellationToken);
        measure = current;
        if (!current.IsAccessible)
        {
            return $"Candidate could not be re-read: {current.ErrorReason ?? "access denied"}; skipped.";
        }

        if (current.ContainsProtectedContent)
        {
            return $"Blocked: protected content found during revalidation ({current.ProtectedContentDetail}); skipped.";
        }

        if (current.ContainsReparsePoint)
        {
            return $"Blocked: reparse point found during revalidation ({current.ReparsePointDetail}); skipped.";
        }

        if (current.IsIncomplete
            || finding.SizeBytes != current.SizeBytes
            || finding.FileCount != current.FileCount
            || finding.LastWriteUtc != current.LastWriteUtc)
        {
            return "Candidate changed since scanning; skipped.";
        }

        var validation = DecisionPolicy.Validate(finding, finding.Decision, profile.AllowPermanentDeletion);
        return validation.IsAllowed ? null : validation.Reason;
    }

    private ActionRecord ExecuteArchive(
        Finding finding,
        Profile profile,
        string? archiveDirectory,
        long size,
        int fileCount)
    {
        if (string.IsNullOrWhiteSpace(archiveDirectory))
        {
            return Failed(finding, "No archive directory is configured; skipped.", size, fileCount);
        }

        var locationError = ArchiveLayout.ValidateArchiveLocation(archiveDirectory, profile.Roots, profile.Exclusions);
        if (locationError is not null)
        {
            return SkippedWithSize(finding, $"Archive directory refused: {locationError}", size, fileCount);
        }

        var destination = ArchiveLayout.GetDestination(archiveDirectory, finding.RootPath, finding.Path);
        if (destination is null)
        {
            return SkippedWithSize(finding, "Candidate is not strictly inside its root; archive destination cannot be resolved.", size, fileCount);
        }

        var move = _archiveService.Move(finding.Path, destination);
        if (move.Success)
        {
            return new ActionRecord(
                finding with { Status = FindingStatus.Archived, FailureReason = null },
                BuildEntry(finding, finding.Decision, ActionOutcome.Moved, size, fileCount, null, destination));
        }

        if (move.DestinationExists)
        {
            return SkippedWithSize(finding, move.Error ?? "Archive destination already exists; skipped.", size, fileCount);
        }

        return Failed(finding, move.Error ?? "Archive move failed.", size, fileCount);
    }

    private ActionRecord ExecuteRecycle(
        Finding finding,
        long size,
        int fileCount,
        IProgress<RecycleProgress>? progress)
    {
        var result = _recycleBin.Recycle(finding.Path, progress);
        return result.Success
            ? new ActionRecord(
                finding with { Status = FindingStatus.Recycled, FailureReason = null },
                BuildEntry(finding, finding.Decision, ActionOutcome.Recycled, size, fileCount, null, null))
            : Failed(finding, result.Error ?? "Recycling failed.", size, fileCount);
    }

    private ActionRecord ExecutePermanent(Finding finding, CleanupRequest request, long size, int fileCount)
    {
        if (!request.PermanentDeletionAcknowledged)
        {
            return SkippedWithSize(finding, "Permanent deletion was not acknowledged; skipped.", size, fileCount);
        }

        var result = _permanentDeletion.DeletePermanently(finding.Path);
        return result.Success
            ? new ActionRecord(
                finding with { Status = FindingStatus.Removed, FailureReason = null },
                BuildEntry(finding, finding.Decision, ActionOutcome.Removed, size, fileCount, null, null))
            : Failed(finding, result.Error ?? "Permanent deletion failed.", size, fileCount);
    }

    private ActionRecord Skipped(Finding finding, string reason, DirectoryMeasure? measure = null)
    {
        return SkippedWithSize(finding, reason, measure?.SizeBytes ?? finding.SizeBytes ?? 0, measure?.FileCount ?? finding.FileCount ?? 0);
    }

    private ActionRecord SkippedWithSize(Finding finding, string reason, long size, int fileCount)
    {
        return new ActionRecord(
            finding with { Status = FindingStatus.Skipped, FailureReason = reason },
            BuildEntry(finding, finding.Decision, ActionOutcome.Skipped, size, fileCount, reason, null));
    }

    private ActionRecord Failed(Finding finding, string reason, long size, int fileCount)
    {
        return new ActionRecord(
            finding with { Status = FindingStatus.Failed, FailureReason = reason },
            BuildEntry(finding, finding.Decision, ActionOutcome.Failed, size, fileCount, reason, null));
    }

    private ActionRecord Cancelled(Finding finding, string reason)
    {
        return new ActionRecord(
            finding,
            BuildEntry(finding, finding.Decision, ActionOutcome.Cancelled, finding.SizeBytes ?? 0, finding.FileCount ?? 0, reason, null));
    }

    private HistoryEntry BuildEntry(
        Finding finding,
        CleanupDecision decision,
        ActionOutcome outcome,
        long size,
        int fileCount,
        string? reason,
        string? archiveDestination)
    {
        return new HistoryEntry
        {
            TimestampUtc = _clock.UtcNow,
            RootPath = finding.RootPath,
            CandidatePath = finding.Path,
            SourceName = finding.TemplateName,
            Decision = decision,
            Outcome = outcome,
            SizeBytes = size,
            FileCount = fileCount,
            FailureReason = reason,
            ArchiveDestination = archiveDestination,
        };
    }
}
