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
    private readonly IHistoryStore _historyStore;
    private readonly IClock _clock;
    private readonly ArchiveHandler _archiveHandler;
    private readonly CleanupItemProcessor _processor;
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
        _historyStore = historyStore;
        _clock = clock;
        _logger = logger;
        _archiveHandler = new ArchiveHandler(environment);
        _processor = new CleanupItemProcessor(fileSystem, archiveService, recycleBin, permanentDeletion, clock, logger);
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
            if (!PassGate(pauseGate, cancellationToken, ref wasCancelled, ref pausedForLater))
            {
                break;
            }

            var outcome = RunItem(action, request, archiveDirectory, plan.Count, wasCancelled, cancellationToken, activity, progress, records, updatedByPath, ref processed);
            wasCancelled |= outcome == ActionOutcome.Cancelled;
        }

        var completedUtc = _clock.UtcNow;
        var recordedRun = records.Count > 0;
        if (recordedRun)
        {
            _historyStore.AppendRun(BuildRun(request, runId, startedUtc, completedUtc, records), request.Settings.HistoryRetentionRuns);
        }

        return BuildResult(request, records, updatedByPath, runId, wasCancelled, pausedForLater, recordedRun);
    }

    /// <summary>
    /// Waits at the pause gate before the next item. Returns false when the gate stopped the run for
    /// later; a cancelled wait marks the run cancelled and still lets the remaining items be recorded.
    /// </summary>
    private static bool PassGate(PauseGate? pauseGate, CancellationToken cancellationToken, ref bool wasCancelled, ref bool pausedForLater)
    {
        if (wasCancelled || pauseGate is null)
        {
            return true;
        }

        if (!WaitUntilResumed(pauseGate, cancellationToken))
        {
            wasCancelled = true;
            return true;
        }

        if (pauseGate.IsStopRequested)
        {
            pausedForLater = true;
            return false;
        }

        return true;
    }

    private ActionOutcome RunItem(
        PlannedAction action,
        CleanupRequest request,
        string? archiveDirectory,
        int total,
        bool wasCancelled,
        CancellationToken cancellationToken,
        IProgress<CleanupActivity>? activity,
        IProgress<CleanupProgress>? progress,
        List<HistoryEntry> records,
        Dictionary<string, Finding> updatedByPath,
        ref int processed)
    {
        var path = action.Finding.Path;
        var recycleProgress = AnnounceStart(action, processed + 1, total, wasCancelled, cancellationToken, activity);
        var record = _processor.ExecuteItem(action, request, archiveDirectory, wasCancelled, cancellationToken, recycleProgress);
        records.Add(record.Entry);
        updatedByPath[path] = record.Finding;
        processed++;
        progress?.Report(new CleanupProgress(processed, total, path, record.Entry.Outcome, record.Entry.FailureReason));
        return record.Entry.Outcome;
    }

    private static IProgress<RecycleProgress>? AnnounceStart(
        PlannedAction action,
        int current,
        int total,
        bool wasCancelled,
        CancellationToken cancellationToken,
        IProgress<CleanupActivity>? activity)
    {
        if (activity is null || wasCancelled || cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var path = action.Finding.Path;
        var recycleProgress = new DelegateProgress<RecycleProgress>(value => activity.Report(
            new CleanupActivity(current, total, path, CleanupItemStage.Recycling, value.WorkDone, value.WorkTotal)));
        activity.Report(new CleanupActivity(current, total, path, CleanupItemStage.Started));
        return recycleProgress;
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

    private CleanupRunRecord BuildRun(CleanupRequest request, string runId, DateTime startedUtc, DateTime completedUtc, List<HistoryEntry> records)
    {
        return new CleanupRunRecord
        {
            Id = runId,
            StartedUtc = startedUtc,
            CompletedUtc = completedUtc,
            ProfileName = request.Profile.Name,
            Entries = records,
        };
    }

    private CleanupResult BuildResult(
        CleanupRequest request,
        List<HistoryEntry> records,
        Dictionary<string, Finding> updatedByPath,
        string runId,
        bool wasCancelled,
        bool pausedForLater,
        bool recordedRun)
    {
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
}
