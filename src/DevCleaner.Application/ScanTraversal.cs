using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Breadth-first discovery traversal. Matches directory names and relative patterns against
/// the enabled templates and custom rules, confirms matches with project markers, skips
/// reparse points, protected version-control metadata and excluded paths, and tracks
/// nested candidates. Directories of one breadth-first level are probed (listing and
/// cache check) in parallel and processed in deterministic breadth-first order.
/// </summary>
internal sealed class ScanTraversal
{
    private const int ParallelProbeChunkSize = 256;
    private const int MinimumParallelBatch = 8;
    private static readonly IReadOnlyDictionary<string, string> EmptyMarkers =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private readonly IFileSystemEnumerator _fileSystem;
    private readonly Profile _profile;
    private readonly IReadOnlyList<CustomRule> _rules;
    private readonly string? _archiveDirectory;
    private readonly IProgress<Finding>? _findingProgress;
    private readonly HashSet<string> _allMarkerPatterns = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seenRoots = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seenCandidatePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<ScanDirectory> _queue = new();
    private readonly HashSet<string> _candidateDirectoryNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly CandidateMatcher _matcher;
    private readonly DirectoryProbeCache _probeCache;

    public ScanTraversal(
        IFileSystemEnumerator fileSystem,
        Profile profile,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> rules,
        string? archiveDirectory,
        IProgress<Finding>? findingProgress,
        IProgress<ScanProgress>? scanProgress,
        ScanDirectoryIndex? cachedIndex = null)
    {
        _fileSystem = fileSystem;
        _profile = profile;
        _rules = rules;
        _archiveDirectory = archiveDirectory;
        _findingProgress = findingProgress;
        BuildDerivedSets(templates, rules);
        _matcher = new CandidateMatcher(
            _allMarkerPatterns, new MarkerPatternIndex(_allMarkerPatterns), rules, _candidateDirectoryNames);
        _probeCache = new DirectoryProbeCache(
            fileSystem, _matcher, scanProgress, Candidates, Warnings, HandleChildDirectory,
            _allMarkerPatterns, cachedIndex);
    }

    private List<Finding> Candidates { get; } = [];

    private List<string> Warnings { get; } = [];

    /// <summary>
    /// Runs discovery and returns its result; the directory index captured during the run is
    /// available through <see cref="BuildIndex"/> when the run completed without cancellation.
    /// </summary>
    public DiscoveryResult Run(
        IReadOnlyList<CleanupTemplate> allTemplates,
        CancellationToken cancellationToken)
    {
        EnqueueRoots(allTemplates);
        while (_queue.Count > 0)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new DiscoveryResult(Candidates, Warnings, _probeCache.DirectoriesVisited, WasCancelled: true);
            }

            var batch = _queue.ToList();
            _queue.Clear();
            if (!ProcessBatch(batch, cancellationToken))
            {
                return new DiscoveryResult(Candidates, Warnings, _probeCache.DirectoriesVisited, WasCancelled: true);
            }
        }

        return new DiscoveryResult(Candidates, Warnings, _probeCache.DirectoriesVisited, WasCancelled: false);
    }

    /// <summary>Builds the directory listing index captured during this traversal.</summary>
    public ScanDirectoryIndex BuildIndex(string signature) => _probeCache.BuildIndex(signature);

    /// <summary>
    /// Collects the marker patterns and candidate directory names the run needs. The sets stay here and
    /// are handed to the collaborators instead of being rebuilt by each of them.
    /// </summary>
    private void BuildDerivedSets(IReadOnlyList<CleanupTemplate> templates, IReadOnlyList<CustomRule> rules)
    {
        foreach (var pattern in templates.SelectMany(t => t.MarkerPatterns))
        {
            _allMarkerPatterns.Add(pattern);
        }

        foreach (var pattern in rules.SelectMany(r => r.RequiredProjectMarkers))
        {
            _allMarkerPatterns.Add(pattern);
        }

        foreach (var name in templates.SelectMany(t => t.CandidateDirectoryNames))
        {
            if (!string.IsNullOrEmpty(name))
            {
                _candidateDirectoryNames.Add(name);
            }
        }
    }

    private void EnqueueRoots(IReadOnlyList<CleanupTemplate> allTemplates)
    {
        var configuredPaths = _profile.Roots
            .Select(root => PathText.Normalize(root.Path))
            .Where(path => path.Length > 0 && PathText.IsAbsolute(path))
            .ToList();
        foreach (var root in _profile.Roots)
        {
            var path = PathText.Normalize(root.Path);
            if (path.Length == 0 || !PathText.IsAbsolute(path))
            {
                Warnings.Add($"Root '{root.Path}' is not an absolute path and was skipped.");
                continue;
            }

            if (!_seenRoots.Add(path))
            {
                continue;
            }

            if (RootPathPolicy.FindContainingPath(configuredPaths, path) is not null)
            {
                Warnings.Add($"Root '{path}' is inside another configured root and was skipped.");
                continue;
            }

            if (!_fileSystem.DirectoryExists(path))
            {
                Warnings.Add($"Root '{path}' does not exist and was skipped.");
                continue;
            }

            var enabled = allTemplates
                .Where(t => t.IsAutoDetected || root.EnabledTemplateIds.Contains(t.Id, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (enabled.Count == 0 && _rules.Count == 0)
            {
                continue;
            }

            _queue.Enqueue(new ScanDirectory(path, path, enabled, EmptyMarkers, null));
        }
    }

    private bool ProcessBatch(List<ScanDirectory> batch, CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < batch.Count; offset += ParallelProbeChunkSize)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            var count = Math.Min(ParallelProbeChunkSize, batch.Count - offset);
            var keepGoing = count < MinimumParallelBatch
                ? _probeCache.ProcessSequentialChunk(batch, offset, count, cancellationToken)
                : _probeCache.ProcessParallelChunk(batch, offset, count, cancellationToken);
            if (!keepGoing)
            {
                return false;
            }
        }

        return true;
    }

    private void HandleChildDirectory(
        ScanDirectory current,
        DirectoryEntryInfo entry,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        if (entry.IsReparsePoint)
        {
            return;
        }

        var name = entry.Name;
        if (ProtectedContentPolicy.DescribeProtectedDirectory(name) is not null)
        {
            return;
        }

        var childPath = PathText.Normalize(entry.Path);
        if (ExclusionMatcher.IsExcluded(childPath, current.RootPath, _profile.Exclusions, _archiveDirectory))
        {
            return;
        }

        var match = _matcher.MatchChild(current, childPath, name, localMarkers, allMarkers);
        if (match is not null && _seenCandidatePaths.Add(childPath))
        {
            var draft = FindingDraftFactory.BuildDraft(current, childPath, match);
            Candidates.Add(draft);
            // Evidence-required templates are reported only after content analysis decides the draft is a finding.
            if (match.Template?.RequiresOutputEvidence != true)
            {
                _findingProgress?.Report(draft);
            }
        }

        if (match?.Template?.IsDependencyFolder == true)
        {
            return;
        }

        var enclosing = match is not null ? childPath : current.EnclosingCandidatePath;
        // Cached entries carry no timestamp (DateTime.MinValue); their children are probed on disk.
        var knownLastWriteUtc = entry.LastWriteUtc > DateTime.MinValue ? entry.LastWriteUtc : (DateTime?)null;
        _queue.Enqueue(new ScanDirectory(childPath, current.RootPath, current.Templates, allMarkers, enclosing, knownLastWriteUtc));
    }
}
