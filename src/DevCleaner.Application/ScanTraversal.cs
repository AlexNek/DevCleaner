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
    private const int ProgressReportIntervalMs = 100;
    private const int ParallelProbeChunkSize = 256;
    private const int MinimumParallelBatch = 8;
    private static readonly IReadOnlyDictionary<string, string> EmptyMarkers =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private readonly IFileSystemEnumerator _fileSystem;
    private readonly Profile _profile;
    private readonly IReadOnlyList<CustomRule> _rules;
    private readonly string? _archiveDirectory;
    private readonly IProgress<Finding>? _findingProgress;
    private readonly IProgress<ScanProgress>? _scanProgress;
    private readonly HashSet<string> _allMarkerPatterns = new(StringComparer.OrdinalIgnoreCase);
    private readonly MarkerPatternIndex _markerIndex;
    private readonly HashSet<string> _seenRoots = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seenCandidatePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ScanDirectoryIndexEntry> _cachedDirectories = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ScanDirectoryIndexEntry> _indexEntries = [];
    private readonly Queue<ScanDirectory> _queue = new();
    private readonly HashSet<string> _candidateDirectoryNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _parallelProbeDegree = Math.Clamp(Environment.ProcessorCount, 2, 8);
    private long _lastDiscoveryReportMs = -1;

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
        _scanProgress = scanProgress;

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

        _markerIndex = new MarkerPatternIndex(_allMarkerPatterns);
        if (cachedIndex is not null)
        {
            foreach (var entry in cachedIndex.Directories)
            {
                var path = PathText.Normalize(entry.Path);
                if (path.Length > 0)
                {
                    _cachedDirectories[path] = entry;
                }
            }
        }
    }

    private List<Finding> Candidates { get; } = [];

    private List<string> Warnings { get; } = [];

    private int DirectoriesVisited { get; set; }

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
                return new DiscoveryResult(Candidates, Warnings, DirectoriesVisited, WasCancelled: true);
            }

            var batch = _queue.ToList();
            _queue.Clear();
            if (!ProcessBatch(batch, cancellationToken))
            {
                return new DiscoveryResult(Candidates, Warnings, DirectoriesVisited, WasCancelled: true);
            }
        }

        return new DiscoveryResult(Candidates, Warnings, DirectoriesVisited, WasCancelled: false);
    }

    /// <summary>Builds the directory listing index captured during this traversal.</summary>
    public ScanDirectoryIndex BuildIndex(string signature)
    {
        return new ScanDirectoryIndex
        {
            Signature = signature,
            Directories = _indexEntries.ToList(),
        };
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
            if (count < MinimumParallelBatch)
            {
                for (var index = 0; index < count; index++)
                {
                    var current = batch[offset + index];
                    ProcessProbe(current, Probe(current), cancellationToken);
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return false;
                    }
                }

                continue;
            }

            var probes = new DirectoryProbe[count];
            try
            {
                Parallel.For(0, count, new ParallelOptions
                {
                    CancellationToken = cancellationToken,
                    MaxDegreeOfParallelism = _parallelProbeDegree,
                }, index => probes[index] = Probe(batch[offset + index]));
            }
            catch (OperationCanceledException)
            {
                return false;
            }

            for (var index = 0; index < count; index++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }

                ProcessProbe(batch[offset + index], probes[index], cancellationToken);
            }
        }

        return true;
    }

    private DirectoryProbe Probe(ScanDirectory current)
    {
        var lastWriteUtc = current.KnownLastWriteUtc ?? _fileSystem.GetDirectoryLastWriteTimeUtc(current.Path);
        if (lastWriteUtc is not null
            && _cachedDirectories.TryGetValue(current.Path, out var cached)
            && cached.LastWriteUtc == lastWriteUtc.Value)
        {
            return new DirectoryProbe(lastWriteUtc, cached, null);
        }

        return new DirectoryProbe(lastWriteUtc, null, _fileSystem.ListDirectory(current.Path));
    }

    private void ProcessProbe(ScanDirectory current, DirectoryProbe probe, CancellationToken cancellationToken)
    {
        DirectoriesVisited++;
        ReportDiscovery(current);

        if (probe.CachedEntry is not null)
        {
            ProcessCachedDirectory(current, probe.CachedEntry, probe.LastWriteUtc!.Value, cancellationToken);
            return;
        }

        var listing = probe.Listing!;
        if (listing.AccessError is not null)
        {
            Warnings.Add($"Cannot read '{current.Path}': {listing.AccessError}");
            return;
        }

        var localMarkers = FindLocalMarkers(listing);
        var allMarkers = MergeMarkers(current.AncestorMarkers, localMarkers);

        foreach (var entry in listing.Directories)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            HandleChildDirectory(current, entry, localMarkers, allMarkers);
        }

        if (probe.LastWriteUtc is not null)
        {
            _indexEntries.Add(new ScanDirectoryIndexEntry
            {
                Path = current.Path,
                LastWriteUtc = probe.LastWriteUtc.Value,
                Directories = listing.Directories
                    .Select(entry => new ScanDirectoryIndexChild
                    {
                        Name = entry.Name,
                        IsReparsePoint = entry.IsReparsePoint,
                    })
                    .ToList(),
                MarkerPatterns = SortedMarkerPatterns(localMarkers),
            });
        }
    }

    private readonly record struct DirectoryProbe(
        DateTime? LastWriteUtc,
        ScanDirectoryIndexEntry? CachedEntry,
        DirectoryListing? Listing);

    private void ProcessCachedDirectory(
        ScanDirectory current,
        ScanDirectoryIndexEntry cached,
        DateTime lastWriteUtc,
        CancellationToken cancellationToken)
    {
        var localMarkers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pattern in cached.MarkerPatterns)
        {
            if (_allMarkerPatterns.Contains(pattern))
            {
                localMarkers[pattern] = current.Path;
            }
        }

        var allMarkers = MergeMarkers(current.AncestorMarkers, localMarkers);
        foreach (var child in cached.Directories)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var entry = new DirectoryEntryInfo(
                PathText.Combine(current.Path, child.Name),
                child.Name,
                child.IsReparsePoint,
                DateTime.MinValue);
            HandleChildDirectory(current, entry, localMarkers, allMarkers);
        }

        _indexEntries.Add(new ScanDirectoryIndexEntry
        {
            Path = current.Path,
            LastWriteUtc = lastWriteUtc,
            Directories = cached.Directories,
            MarkerPatterns = SortedMarkerPatterns(localMarkers),
        });
    }

    private static List<string> SortedMarkerPatterns(IReadOnlyDictionary<string, string> markers)
    {
        return markers.Keys.OrderBy(pattern => pattern, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void ReportDiscovery(ScanDirectory current)
    {
        if (_scanProgress is null)
        {
            return;
        }

        var now = Environment.TickCount64;
        if (_lastDiscoveryReportMs >= 0 && now - _lastDiscoveryReportMs < ProgressReportIntervalMs)
        {
            return;
        }

        _lastDiscoveryReportMs = now;
        _scanProgress.Report(new ScanProgress(
            "Discovering",
            DirectoriesVisited,
            Candidates.Count,
            current.RootPath,
            current.Path));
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

        var match = _rules.Count > 0 || _candidateDirectoryNames.Contains(name)
            ? MatchCandidateFor(current, childPath, name, localMarkers, allMarkers)
            : null;
        if (IsVendoredPackageOutput(current, match))
        {
            match = null;
        }

        if (match is not null && _seenCandidatePaths.Add(childPath))
        {
            var draft = BuildDraft(current, childPath, match);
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

    /// <summary>
    /// True when an evidence-required (generic-name) output candidate belongs to a vendored
    /// third-party package copied into another project's static-asset or dependency location
    /// (for example <c>wwwroot/plugins/ionicons/dist</c>). Such a folder is shipped package
    /// content, not build output of the scanned project, so it is not reported.
    /// </summary>
    private static bool IsVendoredPackageOutput(ScanDirectory current, MatchCandidate? match)
    {
        if (match?.Template?.RequiresOutputEvidence != true)
        {
            return false;
        }

        return current.AncestorMarkers.Values.Any(
            ancestor => VendoredPackagePolicy.IsVendoredLocation(ancestor, current.Path));
    }

    private Dictionary<string, string> FindLocalMarkers(DirectoryListing listing)
    {
        var markers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_allMarkerPatterns.Count == 0 || listing.Files.Count == 0)
        {
            return markers;
        }

        foreach (var file in listing.Files)
        {
            _markerIndex.CollectMatches(file.Name, listing.Path, markers);
        }

        return markers;
    }

    private static IReadOnlyDictionary<string, string> MergeMarkers(
        IReadOnlyDictionary<string, string> ancestors,
        IReadOnlyDictionary<string, string> local)
    {
        if (local.Count == 0)
        {
            return ancestors;
        }

        var merged = new Dictionary<string, string>(ancestors, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in local)
        {
            merged[pair.Key] = pair.Value;
        }

        return merged;
    }

    private MatchCandidate? MatchCandidateFor(
        ScanDirectory current,
        string childPath,
        string name,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        MatchCandidate? best = null;
        var bestScore = int.MinValue;

        foreach (var template in current.Templates)
        {
            var candidate = EvaluateTemplate(template, name, current.Path, localMarkers, allMarkers);
            if (candidate is null)
            {
                continue;
            }

            var score = Score(candidate, isTemplate: true);
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }

        if (_rules.Count > 0)
        {
            var relative = PathText.GetRelativePath(current.RootPath, childPath) ?? name;
            foreach (var rule in _rules)
            {
                var candidate = EvaluateRule(rule, name, relative, childPath, current.Path, localMarkers, allMarkers);
                if (candidate is null)
                {
                    continue;
                }

                var score = Score(candidate, isTemplate: false);
                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }
        }

        return best;
    }

    private static MatchCandidate? EvaluateTemplate(
        CleanupTemplate template,
        string name,
        string parentPath,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        if (!Contains(template.CandidateDirectoryNames, name) || Contains(template.ExcludedNames, name))
        {
            return null;
        }

        var marker = FindMarker(template.MarkerPatterns, template.Scope, localMarkers, allMarkers);
        if (template.IsBuiltIn && !marker.Confirmed)
        {
            return null;
        }

        var suggested = SuggestionPolicy.ForTemplate(template, marker.Confirmed, isStale: false);
        return new MatchCandidate(
            template,
            null,
            marker.Confirmed,
            marker.Pattern,
            marker.ProjectPath ?? parentPath,
            suggested);
    }

    private static MatchCandidate? EvaluateRule(
        CustomRule rule,
        string name,
        string relativePath,
        string childPath,
        string parentPath,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        if (!MatchesRuleName(rule, name, relativePath))
        {
            return null;
        }

        if (Contains(rule.ExcludedNames, name))
        {
            return null;
        }

        if (rule.ExcludedPaths.Any(entry => ExclusionMatcher.MatchesEntry(entry, childPath, relativePath)))
        {
            return null;
        }

        var marker = FindMarker(rule.RequiredProjectMarkers, rule.Scope, localMarkers, allMarkers);
        var suggested = SuggestionPolicy.ForRule(marker.Confirmed, isStale: false);
        return new MatchCandidate(
            null,
            rule,
            marker.Confirmed,
            marker.Pattern,
            marker.ProjectPath ?? parentPath,
            suggested);
    }

    private static bool MatchesRuleName(CustomRule rule, string name, string relativePath)
    {
        if (!string.IsNullOrWhiteSpace(rule.DirectoryName)
            && string.Equals(rule.DirectoryName, name, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(rule.RelativePathPattern)
            && RelativePathPattern.Matches(rule.RelativePathPattern, relativePath);
    }

    private static (bool Confirmed, string? Pattern, string? ProjectPath) FindMarker(
        IReadOnlyList<string> patterns,
        TemplateScope scope,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        if (patterns.Count == 0)
        {
            return (true, null, null);
        }

        var source = scope == TemplateScope.DirectProjectChild ? localMarkers : allMarkers;
        foreach (var pattern in patterns)
        {
            if (source.TryGetValue(pattern, out var projectPath))
            {
                return (true, pattern, projectPath);
            }
        }

        return (false, null, null);
    }

    private static bool Contains(IReadOnlyList<string> values, string name)
    {
        return values.Any(value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
    }

    private static int Score(MatchCandidate candidate, bool isTemplate)
    {
        return (candidate.Confirmed ? 100 : 0)
            + (candidate.SuggestedDecision == CleanupDecision.Keep ? 0 : 10)
            + (isTemplate ? 1 : 0);
    }

    private Finding BuildDraft(ScanDirectory current, string childPath, MatchCandidate match)
    {
        var template = match.Template;
        var rule = match.Rule;
        var warnings = new List<string>();
        if (!match.Confirmed)
        {
            var markers = template is not null ? template.MarkerPatterns : rule!.RequiredProjectMarkers;
            warnings.Add(
                $"Unconfirmed: no project marker ({string.Join(", ", markers)}) found; this folder may belong "
                + "to a different layout — inspect before acting.");
        }

        return new Finding
        {
            Path = childPath,
            RootPath = current.RootPath,
            ProjectPath = match.ProjectPath,
            TemplateId = template?.Id ?? rule!.Id,
            TemplateName = template?.Name ?? rule!.Name,
            CustomRuleId = rule?.Id,
            IsConfirmed = match.Confirmed,
            MarkerMatched = match.MarkerPattern,
            Warnings = warnings,
            ParentCandidatePath = current.EnclosingCandidatePath,
            IsDependencyFolder = template?.IsDependencyFolder == true,
            IsGeneratedOutput = template?.IsGeneratedOutput == true,
            SuggestedDecision = match.SuggestedDecision,
            Decision = CleanupDecision.Keep,
            Status = FindingStatus.Discovered,
            IsFullyAnalyzed = false,
        };
    }
}
