using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Application;

/// <summary>
/// Runs the asynchronous size, age and protection analysis for discovered candidates.
/// Analysis is bounded in parallelism and cancellation-aware; results are
/// reported incrementally so the UI can update rows while the scan runs.
/// </summary>
public sealed class ScanEngine : IScanEngine
{
    private const int ProgressReportIntervalMs = 100;
    private readonly IFileSystemEnumerator _fileSystem;
    private readonly ILogger _logger;
    private readonly object _reportLock = new();
    private readonly BuildConfigEvidence _buildConfigEvidence;
    private readonly NestedCandidateAggregator _aggregator;

    public ScanEngine(IFileSystemEnumerator fileSystem, ILogger logger)
    {
        _fileSystem = fileSystem;
        _logger = logger;
        _buildConfigEvidence = new BuildConfigEvidence(fileSystem);
        _aggregator = new NestedCandidateAggregator(fileSystem);
    }

    public async Task<AnalysisResult> AnalyzeAsync(
        IReadOnlyList<Finding> candidates,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        ProtectionLevel protectionLevel,
        int ageThresholdDays,
        DateTime nowUtc,
        IProgress<Finding>? progress,
        IProgress<ScanProgress>? scanProgress,
        int directoriesVisited,
        CancellationToken cancellationToken)
    {
        var results = new Finding[candidates.Count];
        var completed = new int[1];
        var nextIndex = new int[] { -1 };
        var lastAnalyzingReportMs = new long[] { -1 };
        var nestedChildren = NestedAggregationState.BuildNestedChildPaths(candidates);

        await RunWorkers(
            candidates, nestedChildren, nextIndex, results, templatesById, protectionLevel,
            ageThresholdDays, nowUtc, progress, scanProgress, lastAnalyzingReportMs,
            directoriesVisited, completed, cancellationToken).ConfigureAwait(false);

        if (!cancellationToken.IsCancellationRequested)
        {
            _aggregator.CombineNestedResults(
                candidates, nestedChildren, results, templatesById, protectionLevel,
                ageThresholdDays, nowUtc, progress, cancellationToken);
        }

        var findings = NestedCandidateAggregator.AssembleFindings(candidates, results, templatesById);

        return new AnalysisResult(findings, cancellationToken.IsCancellationRequested);
    }

    private Task RunWorkers(
        IReadOnlyList<Finding> candidates,
        IReadOnlyDictionary<string, HashSet<string>> nestedChildren,
        int[] nextIndex,
        Finding[] results,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        ProtectionLevel protectionLevel,
        int ageThresholdDays,
        DateTime nowUtc,
        IProgress<Finding>? progress,
        IProgress<ScanProgress>? scanProgress,
        long[] lastAnalyzingReportMs,
        int directoriesVisited,
        int[] completed,
        CancellationToken cancellationToken)
    {
        var workerCount = Math.Min(Math.Max(2, Environment.ProcessorCount), candidates.Count);
        var workers = new List<Task>(workerCount);
        for (var i = 0; i < workerCount; i++)
        {
            workers.Add(Task.Run(
                () => AnalyzeWorker(
                    candidates, nestedChildren, nextIndex, results, templatesById, protectionLevel,
                    ageThresholdDays, nowUtc, progress, scanProgress, lastAnalyzingReportMs,
                    directoriesVisited, completed, cancellationToken),
                CancellationToken.None));
        }

        return Task.WhenAll(workers);
    }

    private void AnalyzeWorker(
        IReadOnlyList<Finding> candidates,
        IReadOnlyDictionary<string, HashSet<string>> nestedChildren,
        int[] nextIndex,
        Finding[] results,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        ProtectionLevel protectionLevel,
        int ageThresholdDays,
        DateTime nowUtc,
        IProgress<Finding>? progress,
        IProgress<ScanProgress>? scanProgress,
        long[] lastAnalyzingReportMs,
        int directoriesVisited,
        int[] completed,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var index = Interlocked.Increment(ref nextIndex[0]);
            if (index >= candidates.Count)
            {
                return;
            }

            var draft = candidates[index];
            try
            {
                AnalyzeAndPublish(
                    index, draft, candidates, nestedChildren, results, templatesById, protectionLevel,
                    ageThresholdDays, nowUtc, progress, scanProgress, lastAnalyzingReportMs,
                    directoriesVisited, completed, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                results[index] = draft;
            }
            catch (Exception ex)
            {
                results[index] = DescribeFailure(draft, ex);
            }
        }
    }

    private void AnalyzeAndPublish(
        int index,
        Finding draft,
        IReadOnlyList<Finding> candidates,
        IReadOnlyDictionary<string, HashSet<string>> nestedChildren,
        Finding[] results,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        ProtectionLevel protectionLevel,
        int ageThresholdDays,
        DateTime nowUtc,
        IProgress<Finding>? progress,
        IProgress<ScanProgress>? scanProgress,
        long[] lastAnalyzingReportMs,
        int directoriesVisited,
        int[] completed,
        CancellationToken cancellationToken)
    {
        var excluded = nestedChildren.TryGetValue(draft.Path, out var childPaths) ? childPaths : null;
        var final = AnalyzeOne(draft, templatesById, protectionLevel, ageThresholdDays, nowUtc, excluded, cancellationToken);
        results[index] = final;
        var done = Interlocked.Increment(ref completed[0]);
        lock (_reportLock)
        {
            if (!NestedCandidateAggregator.IsDroppedGenericOutput(final, templatesById))
            {
                progress?.Report(final);
            }

            ReportAnalyzingProgress(
                scanProgress, lastAnalyzingReportMs, directoriesVisited, done, candidates.Count, final);
        }
    }

    private Finding DescribeFailure(Finding draft, Exception ex)
    {
        _logger.LogWarning(ex, "Analysis failed for {Path}", draft.Path);
        return draft with
        {
            Status = FindingStatus.Inaccessible,
            FailureReason = ex.Message,
            IsFullyAnalyzed = true,
            SuggestedDecision = CleanupDecision.Keep,
        };
    }

    private static void ReportAnalyzingProgress(
        IProgress<ScanProgress>? scanProgress,
        long[] lastReportMs,
        int directoriesVisited,
        int done,
        int totalCandidates,
        Finding final)
    {
        if (scanProgress is null)
        {
            return;
        }

        var now = Environment.TickCount64;
        var isFinal = done >= totalCandidates;
        if (!isFinal && lastReportMs[0] >= 0 && now - lastReportMs[0] < ProgressReportIntervalMs)
        {
            return;
        }

        lastReportMs[0] = now;
        scanProgress.Report(new ScanProgress(
            ScanPhase.Analyzing,
            directoriesVisited,
            done,
            final.RootPath,
            final.Path));
    }

    private Finding AnalyzeOne(
        Finding draft,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        ProtectionLevel protectionLevel,
        int ageThresholdDays,
        DateTime nowUtc,
        IReadOnlySet<string>? excludedDirectories,
        CancellationToken cancellationToken)
    {
        var measure = _fileSystem.MeasureDirectory(
            draft.Path,
            ProtectedContentPolicy.CheckFor(draft, protectionLevel),
            cancellationToken,
            excludedDirectories);
        var template = FindingBuilder.FindTemplate(draft, templatesById);
        if (template?.RequiresOutputEvidence == true
            && OutputEvidencePolicy.Classify(measure.Evidence) == OutputEvidenceVerdict.Unclassified)
        {
            var declaring = _buildConfigEvidence.FindDeclaringConfig(draft.ProjectPath, PathText.GetLeaf(draft.Path));
            if (declaring is not null)
            {
                measure = measure with { Evidence = measure.Evidence with { DeclaredByConfig = declaring } };
            }
        }

        return FindingBuilder.BuildFinding(draft, measure, templatesById, ageThresholdDays, nowUtc);
    }
}
