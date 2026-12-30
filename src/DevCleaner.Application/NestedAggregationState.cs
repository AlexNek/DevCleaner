using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Carries the running totals when a parent candidate is re-measured from its nested children, and
/// the index builders that tell the aggregation which candidate encloses which.
/// </summary>
internal sealed class NestedAggregationState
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

    /// <summary>
    /// Starts the totals from the parent's own analyzed finding, so only its children still have to
    /// be folded in.
    /// </summary>
    public static NestedAggregationState FromParent(Finding parentRaw)
    {
        var parentEvidence = parentRaw.OutputEvidence ?? OutputEvidence.Empty;
        return new NestedAggregationState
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
    }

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

    /// <summary>Child paths grouped by the candidate that encloses them.</summary>
    internal static Dictionary<string, HashSet<string>> BuildNestedChildPaths(IReadOnlyList<Finding> candidates)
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

    /// <summary>The declared parent of each candidate that has one.</summary>
    internal static Dictionary<string, string?> BuildParentPaths(IReadOnlyList<Finding> candidates)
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

    /// <summary>Candidate positions grouped by the path of the candidate that encloses them.</summary>
    internal static Dictionary<string, List<int>> BuildChildIndices(IReadOnlyList<Finding> candidates)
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
}
