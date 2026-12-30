using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Application;

/// <summary>
/// Executes one planned cleanup item: revalidates it, performs the decided action, and pairs the
/// updated finding with the history entry that records the outcome.
/// </summary>
internal sealed class CleanupItemProcessor
{
    private readonly CleanupItemRevalidator _revalidator;
    private readonly IArchiveService _archiveService;
    private readonly IRecycleBin _recycleBin;
    private readonly IPermanentDeletionService _permanentDeletion;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    public CleanupItemProcessor(
        IFileSystemEnumerator fileSystem,
        IArchiveService archiveService,
        IRecycleBin recycleBin,
        IPermanentDeletionService permanentDeletion,
        IClock clock,
        ILogger logger)
    {
        _revalidator = new CleanupItemRevalidator(fileSystem);
        _archiveService = archiveService;
        _recycleBin = recycleBin;
        _permanentDeletion = permanentDeletion;
        _clock = clock;
        _logger = logger;
    }

    internal ActionRecord ExecuteItem(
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

        var reason = _revalidator.Revalidate(finding, request.Profile, archiveDirectory, cancellationToken, out var measure);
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
