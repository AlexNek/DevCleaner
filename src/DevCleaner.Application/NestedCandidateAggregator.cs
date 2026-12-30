using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Resolves the nesting between candidates: re-measures a parent folder from the children found
/// inside it, and drops the generic output folders whose evidence says they were hand-written.
/// </summary>
internal sealed class NestedCandidateAggregator
{
    private readonly IFileSystemEnumerator _fileSystem;

    public NestedCandidateAggregator(IFileSystemEnumerator fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>
    /// The final finding list: each analyzed result, or the draft when analysis never completed,
    /// minus dropped generic output folders — with the children of a dropped folder re-attached to
    /// the nearest surviving ancestor.
    /// </summary>
    internal static List<Finding> AssembleFindings(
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

        var parentsByPath = droppedPaths.Count == 0 ? null : NestedAggregationState.BuildParentPaths(candidates);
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

    internal static bool IsDroppedGenericOutput(Finding finding, IReadOnlyDictionary<string, CleanupTemplate> templatesById)
    {
        var template = FindingBuilder.FindTemplate(finding, templatesById);
        return template?.RequiresOutputEvidence == true
            && OutputEvidencePolicy.Classify(finding.OutputEvidence ?? OutputEvidence.Empty) == OutputEvidenceVerdict.AuthoredOnly;
    }

    /// <summary>
    /// Rebuilds every parent finding from its analyzed children, deepest folder first so a nested
    /// parent is already combined before the folder enclosing it is measured.
    /// </summary>
    internal void CombineNestedResults(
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

        var childIndices = NestedAggregationState.BuildChildIndices(candidates);
        foreach (var index in ParentIndicesOf(candidates, childIndices))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (!TryCombineOne(
                index, candidates, results, childIndices, templatesById,
                protectionLevel, ageThresholdDays, nowUtc, progress, cancellationToken))
            {
                return;
            }
        }
    }

    private static List<int> ParentIndicesOf(
        IReadOnlyList<Finding> candidates,
        Dictionary<string, List<int>> childIndices)
    {
        return Enumerable.Range(0, candidates.Count)
            .Where(index => childIndices.ContainsKey(candidates[index].Path))
            .OrderByDescending(index => candidates[index].Path.Length)
            .ToList();
    }

    /// <summary>Returns false when cancellation interrupted the parent's re-measure.</summary>
    private bool TryCombineOne(
        int index,
        IReadOnlyList<Finding> candidates,
        Finding[] results,
        Dictionary<string, List<int>> childIndices,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        ProtectionLevel protectionLevel,
        int ageThresholdDays,
        DateTime nowUtc,
        IProgress<Finding>? progress,
        CancellationToken cancellationToken)
    {
        var draft = candidates[index];
        var raw = results[index];
        if (raw is null || !raw.IsFullyAnalyzed || raw.Status == FindingStatus.Inaccessible)
        {
            return true;
        }

        DirectoryMeasure measure;
        try
        {
            measure = AggregateChildren(
                draft, raw, childIndices[draft.Path], candidates, results, protectionLevel, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        var combined = FindingBuilder.BuildFinding(draft, measure, templatesById, ageThresholdDays, nowUtc);
        results[index] = combined;
        if (!IsDroppedGenericOutput(combined, templatesById))
        {
            progress?.Report(combined);
        }

        return true;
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
        var state = NestedAggregationState.FromParent(parentRaw);
        foreach (var childIndex in childIndices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MergeChild(state, childIndex, candidates, results, parentCheck, protectionLevel, cancellationToken);
        }

        return state.ToMeasure();
    }

    private void MergeChild(
        NestedAggregationState state,
        int childIndex,
        IReadOnlyList<Finding> candidates,
        Finding[] results,
        ProtectedContentCheck parentCheck,
        ProtectionLevel protectionLevel,
        CancellationToken cancellationToken)
    {
        var child = results[childIndex];
        if (child is null)
        {
            return;
        }

        if (!child.IsFullyAnalyzed || child.Status == FindingStatus.Inaccessible)
        {
            state.IsIncomplete = true;
            return;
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
            return;
        }

        var checkMeasure = _fileSystem.MeasureDirectory(child.Path, parentCheck, cancellationToken);
        if (!checkMeasure.IsAccessible)
        {
            state.IsIncomplete = true;
            return;
        }

        MergeProtection(state, checkMeasure);
    }

    private static void MergeProtection(NestedAggregationState state, Finding finding)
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

    private static void MergeProtection(NestedAggregationState state, DirectoryMeasure measure)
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
}
