using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Application;

/// <summary>
/// Runs the asynchronous size, age and protection analysis for discovered candidates.
/// Analysis is bounded in parallelism and cancellation-aware; results are
/// reported incrementally so the UI can update rows while the scan runs.
/// </summary>
internal sealed class ScanEngine
{
    private const int ProgressReportIntervalMs = 100;
    private readonly IFileSystemEnumerator _fileSystem;
    private readonly ILogger _logger;
    private readonly object _reportLock = new();
    private readonly BuildConfigEvidence _buildConfigEvidence;

    public ScanEngine(IFileSystemEnumerator fileSystem, ILogger logger)
    {
        _fileSystem = fileSystem;
        _logger = logger;
        _buildConfigEvidence = new BuildConfigEvidence(fileSystem);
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
        var nestedChildren = BuildNestedChildPaths(candidates);
        var workerCount = Math.Min(Math.Max(2, Environment.ProcessorCount), candidates.Count);
        var workers = new List<Task>(workerCount);

        for (var i = 0; i < workerCount; i++)
        {
            workers.Add(Task.Run(
                () => AnalyzeWorker(
                    candidates,
                    nestedChildren,
                    nextIndex,
                    results,
                    templatesById,
                    protectionLevel,
                    ageThresholdDays,
                    nowUtc,
                    progress,
                    scanProgress,
                    lastAnalyzingReportMs,
                    directoriesVisited,
                    completed,
                    cancellationToken),
                CancellationToken.None));
        }

        await Task.WhenAll(workers).ConfigureAwait(false);

        if (!cancellationToken.IsCancellationRequested)
        {
            CombineNestedResults(
                candidates,
                nestedChildren,
                results,
                templatesById,
                protectionLevel,
                ageThresholdDays,
                nowUtc,
                progress,
                cancellationToken);
        }

        var findings = AssembleFindings(candidates, results, templatesById);

        return new AnalysisResult(findings, cancellationToken.IsCancellationRequested);
    }

    private static List<Finding> AssembleFindings(
        IReadOnlyList<Finding> candidates,
        Finding[] results,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById)
    {
        var droppedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < candidates.Count; i++)
        {
            var finding = results[i] ?? candidates[i];
            if (IsDroppedGenericOutput(finding, templatesById))
            {
                droppedPaths.Add(finding.Path);
            }
        }

        var parentsByPath = droppedPaths.Count == 0 ? null : BuildParentPaths(candidates);
        var findings = new List<Finding>(candidates.Count);
        for (var i = 0; i < candidates.Count; i++)
        {
            var finding = results[i] ?? candidates[i];
            if (droppedPaths.Contains(finding.Path))
            {
                continue;
            }

            if (parentsByPath is not null && finding.ParentCandidatePath is not null)
            {
                var parent = finding.ParentCandidatePath;
                while (parent is not null && droppedPaths.Contains(parent))
                {
                    parent = parentsByPath.TryGetValue(parent, out var next) ? next : null;
                }

                finding = finding with { ParentCandidatePath = parent };
            }

            findings.Add(finding);
        }

        return findings;
    }

    private static Dictionary<string, string?> BuildParentPaths(IReadOnlyList<Finding> candidates)
    {
        var parents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates)
        {
            if (candidate.ParentCandidatePath is not null)
            {
                parents[candidate.Path] = candidate.ParentCandidatePath;
            }
        }

        return parents;
    }

    private static bool IsDroppedGenericOutput(Finding finding, IReadOnlyDictionary<string, CleanupTemplate> templatesById)
    {
        var template = FindTemplate(finding, templatesById);
        return template?.RequiresOutputEvidence == true
            && OutputEvidencePolicy.Classify(finding.OutputEvidence ?? OutputEvidence.Empty) == OutputEvidenceVerdict.AuthoredOnly;
    }

    private static CleanupTemplate? FindTemplate(Finding finding, IReadOnlyDictionary<string, CleanupTemplate> templatesById)
    {
        return finding.CustomRuleId is null && templatesById.TryGetValue(finding.TemplateId, out var template)
            ? template
            : null;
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
                var excluded = nestedChildren.TryGetValue(draft.Path, out var childPaths) ? childPaths : null;
                var final = AnalyzeOne(draft, templatesById, protectionLevel, ageThresholdDays, nowUtc, excluded, cancellationToken);
                results[index] = final;
                var done = Interlocked.Increment(ref completed[0]);
                lock (_reportLock)
                {
                    if (!IsDroppedGenericOutput(final, templatesById))
                    {
                        progress?.Report(final);
                    }

                    ReportAnalyzingProgress(
                        scanProgress,
                        lastAnalyzingReportMs,
                        directoriesVisited,
                        done,
                        candidates.Count,
                        final);
                }
            }
            catch (OperationCanceledException)
            {
                results[index] = draft;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Analysis failed for {Path}", draft.Path);
                results[index] = draft with
                {
                    Status = FindingStatus.Inaccessible,
                    FailureReason = ex.Message,
                    IsFullyAnalyzed = true,
                    SuggestedDecision = CleanupDecision.Keep,
                };
            }
        }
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
            "Analyzing",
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
        var template = FindTemplate(draft, templatesById);
        if (template?.RequiresOutputEvidence == true
            && OutputEvidencePolicy.Classify(measure.Evidence) == OutputEvidenceVerdict.Unclassified)
        {
            var declaring = _buildConfigEvidence.FindDeclaringConfig(draft.ProjectPath, PathText.GetLeaf(draft.Path));
            if (declaring is not null)
            {
                measure = measure with { Evidence = measure.Evidence with { DeclaredByConfig = declaring } };
            }
        }

        return BuildFinding(draft, measure, templatesById, ageThresholdDays, nowUtc);
    }

    private static Finding BuildFinding(
        Finding draft,
        DirectoryMeasure measure,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        int ageThresholdDays,
        DateTime nowUtc)
    {
        if (!measure.IsAccessible)
        {
            return draft with
            {
                Status = FindingStatus.Inaccessible,
                FailureReason = measure.ErrorReason,
                SizeBytes = null,
                FileCount = null,
                LastWriteUtc = null,
                SuggestedDecision = CleanupDecision.Keep,
                IsFullyAnalyzed = true,
            };
        }

        var stale = SuggestionPolicy.IsStale(measure.LastWriteUtc, nowUtc, ageThresholdDays);
        var blocked = measure.ContainsProtectedContent || measure.ContainsReparsePoint;
        var template = FindTemplate(draft, templatesById);
        var requiresEvidence = template?.RequiresOutputEvidence == true;
        var verdict = requiresEvidence ? OutputEvidencePolicy.Classify(measure.Evidence) : OutputEvidenceVerdict.Output;
        var insufficientEvidence = requiresEvidence
            && verdict is OutputEvidenceVerdict.Mixed or OutputEvidenceVerdict.Unclassified;
        var suggested = blocked || insufficientEvidence
            ? CleanupDecision.Keep
            : ResolveSuggestion(draft, templatesById, stale);

        var warnings = draft.Warnings.ToList();
        if (measure.IsIncomplete)
        {
            warnings.Add("Size is incomplete: some files or folders could not be read.");
        }

        if (measure.ContainsProtectedContent)
        {
            warnings.Add($"Blocked: protected content ({measure.ProtectedContentDetail}).");
        }

        if (measure.ContainsReparsePoint)
        {
            warnings.Add($"Blocked: reparse point ({measure.ReparsePointDetail}).");
        }

        if (requiresEvidence)
        {
            AddEvidenceWarning(warnings, verdict, measure.Evidence);
        }

        return draft with
        {
            SizeBytes = measure.SizeBytes,
            FileCount = measure.FileCount,
            LastWriteUtc = measure.LastWriteUtc,
            SizeIsIncomplete = measure.IsIncomplete,
            ContainsProtectedContent = measure.ContainsProtectedContent,
            ProtectedContentDetail = measure.ProtectedContentDetail,
            ContainsReparsePoint = measure.ContainsReparsePoint,
            ReparsePointDetail = measure.ReparsePointDetail,
            OutputEvidence = measure.Evidence,
            SuggestedDecision = suggested,
            Status = blocked ? FindingStatus.Blocked : FindingStatus.Discovered,
            Warnings = warnings,
            IsFullyAnalyzed = true,
        };
    }

    private static void AddEvidenceWarning(List<string> warnings, OutputEvidenceVerdict verdict, OutputEvidence evidence)
    {
        switch (verdict)
        {
            case OutputEvidenceVerdict.Mixed:
                warnings.Add(
                    $"Mixed content: generated build files (for example '{evidence.GeneratedSample}') are mixed with "
                    + $"hand-written files (for example '{evidence.AuthoredSample}'). Check the folder yourself before removing it.");
                break;
            case OutputEvidenceVerdict.Unclassified:
                warnings.Add(DescribeUnclassified(evidence));
                break;
        }
    }

    private static string DescribeUnclassified(OutputEvidence evidence)
    {
        const string tail = " Check the folder yourself before removing it.";
        if (evidence.OtherFileCount == 1)
        {
            return $"No build output recognized: '{evidence.OtherSample}' does not look like a generated file.{tail}";
        }

        return "No build output recognized: the "
            + $"{DescribeFileCount(evidence.OtherFileCount)} (for example '{evidence.OtherSample}') do not look generated.{tail}";
    }

    private static string DescribeFileCount(int count)
    {
        return count == 1 ? "1 file" : $"{count} files";
    }

    private static Dictionary<string, HashSet<string>> BuildNestedChildPaths(IReadOnlyList<Finding> candidates)
    {
        var children = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates)
        {
            if (candidate.ParentCandidatePath is null)
            {
                continue;
            }

            if (!children.TryGetValue(candidate.ParentCandidatePath, out var paths))
            {
                paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                children[candidate.ParentCandidatePath] = paths;
            }

            paths.Add(candidate.Path);
        }

        return children;
    }

    private void CombineNestedResults(
        IReadOnlyList<Finding> candidates,
        IReadOnlyDictionary<string, HashSet<string>> nestedChildren,
        Finding[] results,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        ProtectionLevel protectionLevel,
        int ageThresholdDays,
        DateTime nowUtc,
        IProgress<Finding>? progress,
        CancellationToken cancellationToken)
    {
        if (nestedChildren.Count == 0)
        {
            return;
        }

        var childIndices = BuildChildIndices(candidates);
        var parents = Enumerable.Range(0, candidates.Count)
            .Where(index => childIndices.ContainsKey(candidates[index].Path))
            .OrderByDescending(index => candidates[index].Path.Length)
            .ToList();
        foreach (var index in parents)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var draft = candidates[index];
            var raw = results[index];
            if (raw is null || !raw.IsFullyAnalyzed || raw.Status == FindingStatus.Inaccessible)
            {
                continue;
            }

            DirectoryMeasure measure;
            try
            {
                measure = AggregateChildren(
                    draft,
                    raw,
                    childIndices[draft.Path],
                    candidates,
                    results,
                    protectionLevel,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var combined = BuildFinding(draft, measure, templatesById, ageThresholdDays, nowUtc);
            results[index] = combined;
            if (!IsDroppedGenericOutput(combined, templatesById))
            {
                progress?.Report(combined);
            }
        }
    }

    private static Dictionary<string, List<int>> BuildChildIndices(IReadOnlyList<Finding> candidates)
    {
        var map = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < candidates.Count; i++)
        {
            var parent = candidates[i].ParentCandidatePath;
            if (parent is null)
            {
                continue;
            }

            if (!map.TryGetValue(parent, out var list))
            {
                list = [];
                map[parent] = list;
            }

            list.Add(i);
        }

        return map;
    }

    private DirectoryMeasure AggregateChildren(
        Finding parentDraft,
        Finding parentRaw,
        IReadOnlyList<int> childIndices,
        IReadOnlyList<Finding> candidates,
        Finding[] results,
        ProtectionLevel protectionLevel,
        CancellationToken cancellationToken)
    {
        var parentCheck = ProtectedContentPolicy.CheckFor(parentDraft, protectionLevel);
        var parentEvidence = parentRaw.OutputEvidence ?? OutputEvidence.Empty;
        var state = new AggregateState
        {
            SizeBytes = parentRaw.SizeBytes ?? 0,
            FileCount = parentRaw.FileCount ?? 0,
            LastWriteUtc = parentRaw.LastWriteUtc,
            ContainsProtectedContent = parentRaw.ContainsProtectedContent,
            ProtectedContentDetail = parentRaw.ProtectedContentDetail,
            ContainsReparsePoint = parentRaw.ContainsReparsePoint,
            ReparsePointDetail = parentRaw.ReparsePointDetail,
            IsIncomplete = parentRaw.SizeIsIncomplete,
            GeneratedFileCount = parentEvidence.GeneratedFileCount,
            GeneratedSample = parentEvidence.GeneratedSample,
            AuthoredFileCount = parentEvidence.AuthoredFileCount,
            AuthoredSample = parentEvidence.AuthoredSample,
            OtherFileCount = parentEvidence.OtherFileCount,
            OtherSample = parentEvidence.OtherSample,
            DeclaredByConfig = parentEvidence.DeclaredByConfig,
        };

        foreach (var childIndex in childIndices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var child = results[childIndex];
            if (child is null)
            {
                continue;
            }

            if (!child.IsFullyAnalyzed || child.Status == FindingStatus.Inaccessible)
            {
                state.IsIncomplete = true;
                continue;
            }

            state.SizeBytes += child.SizeBytes ?? 0;
            state.FileCount += child.FileCount ?? 0;
            state.AddEvidence(child.OutputEvidence);
            if (child.LastWriteUtc is not null
                && (state.LastWriteUtc is null || child.LastWriteUtc > state.LastWriteUtc))
            {
                state.LastWriteUtc = child.LastWriteUtc;
            }

            var childCheck = ProtectedContentPolicy.CheckFor(candidates[childIndex], protectionLevel);
            if (childCheck == parentCheck)
            {
                MergeProtection(state, child);
            }
            else
            {
                var checkMeasure = _fileSystem.MeasureDirectory(child.Path, parentCheck, cancellationToken);
                if (!checkMeasure.IsAccessible)
                {
                    state.IsIncomplete = true;
                    continue;
                }

                MergeProtection(state, checkMeasure);
            }
        }

        return state.ToMeasure();
    }

    private static void MergeProtection(AggregateState state, Finding finding)
    {
        if (finding.ContainsProtectedContent && !state.ContainsProtectedContent)
        {
            state.ContainsProtectedContent = true;
            state.ProtectedContentDetail = finding.ProtectedContentDetail;
        }

        if (finding.ContainsReparsePoint && !state.ContainsReparsePoint)
        {
            state.ContainsReparsePoint = true;
            state.ReparsePointDetail = finding.ReparsePointDetail;
        }

        state.IsIncomplete |= finding.SizeIsIncomplete;
    }

    private static void MergeProtection(AggregateState state, DirectoryMeasure measure)
    {
        if (measure.ContainsProtectedContent && !state.ContainsProtectedContent)
        {
            state.ContainsProtectedContent = true;
            state.ProtectedContentDetail = measure.ProtectedContentDetail;
        }

        if (measure.ContainsReparsePoint && !state.ContainsReparsePoint)
        {
            state.ContainsReparsePoint = true;
            state.ReparsePointDetail = measure.ReparsePointDetail;
        }

        state.IsIncomplete |= measure.IsIncomplete;
    }

    private sealed class AggregateState
    {
        public long SizeBytes { get; set; }

        public int FileCount { get; set; }

        public DateTime? LastWriteUtc { get; set; }

        public bool ContainsProtectedContent { get; set; }

        public string? ProtectedContentDetail { get; set; }

        public bool ContainsReparsePoint { get; set; }

        public string? ReparsePointDetail { get; set; }

        public bool IsIncomplete { get; set; }

        public int GeneratedFileCount { get; set; }

        public string? GeneratedSample { get; set; }

        public int AuthoredFileCount { get; set; }

        public string? AuthoredSample { get; set; }

        public int OtherFileCount { get; set; }

        public string? OtherSample { get; set; }

        public string? DeclaredByConfig { get; set; }

        public void AddEvidence(OutputEvidence? evidence)
        {
            if (evidence is null)
            {
                return;
            }

            if (evidence.GeneratedFileCount > 0)
            {
                GeneratedFileCount += evidence.GeneratedFileCount;
                GeneratedSample ??= evidence.GeneratedSample;
            }

            if (evidence.AuthoredFileCount > 0)
            {
                AuthoredFileCount += evidence.AuthoredFileCount;
                AuthoredSample ??= evidence.AuthoredSample;
            }

            if (evidence.OtherFileCount > 0)
            {
                OtherFileCount += evidence.OtherFileCount;
                OtherSample ??= evidence.OtherSample;
            }

            DeclaredByConfig ??= evidence.DeclaredByConfig;
        }

        public DirectoryMeasure ToMeasure()
        {
            return new DirectoryMeasure
            {
                SizeBytes = SizeBytes,
                FileCount = FileCount,
                LastWriteUtc = LastWriteUtc,
                ContainsProtectedContent = ContainsProtectedContent,
                ProtectedContentDetail = ProtectedContentDetail,
                ContainsReparsePoint = ContainsReparsePoint,
                ReparsePointDetail = ReparsePointDetail,
                IsAccessible = true,
                IsIncomplete = IsIncomplete,
                Evidence = new OutputEvidence
                {
                    GeneratedFileCount = GeneratedFileCount,
                    GeneratedSample = GeneratedSample,
                    AuthoredFileCount = AuthoredFileCount,
                    AuthoredSample = AuthoredSample,
                    OtherFileCount = OtherFileCount,
                    OtherSample = OtherSample,
                    DeclaredByConfig = DeclaredByConfig,
                },
            };
        }
    }

    private static CleanupDecision ResolveSuggestion(
        Finding draft,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        bool stale)
    {
        if (draft.CustomRuleId is not null)
        {
            return SuggestionPolicy.ForRule(draft.IsConfirmed, stale);
        }

        var template = FindTemplate(draft, templatesById);
        return template is not null
            ? SuggestionPolicy.ForTemplate(template, draft.IsConfirmed, stale)
            : SuggestionPolicy.ForRule(draft.IsConfirmed, stale);
    }
}
