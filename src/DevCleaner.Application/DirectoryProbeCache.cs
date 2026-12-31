using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// The cached-index half of a discovery run: it probes a directory for a reusable listing, replays the
/// cached children or the fresh listing through the traversal's child handler, records the index entry
/// the next run will read back, and announces discovery progress.
/// </summary>
internal sealed class DirectoryProbeCache
{
    private const int ProgressReportIntervalMs = 100;

    private readonly IFileSystemEnumerator _fileSystem;
    private readonly CandidateMatcher _matcher;
    private readonly IProgress<ScanProgress>? _scanProgress;
    private readonly List<Finding> _candidates;
    private readonly List<string> _warnings;
    private readonly Action<
        ScanDirectory,
        DirectoryEntryInfo,
        IReadOnlyDictionary<string, string>,
        IReadOnlyDictionary<string, string>> _handleChildDirectory;
    private readonly HashSet<string> _allMarkerPatterns;
    private readonly Dictionary<string, ScanDirectoryIndexEntry> _cachedDirectories = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ScanDirectoryIndexEntry> _indexEntries = [];
    private readonly int _parallelProbeDegree = Math.Clamp(Environment.ProcessorCount, 2, 8);
    private long _lastDiscoveryReportMs = -1;

    public DirectoryProbeCache(
        IFileSystemEnumerator fileSystem,
        CandidateMatcher matcher,
        IProgress<ScanProgress>? scanProgress,
        List<Finding> candidates,
        List<string> warnings,
        Action<
            ScanDirectory,
            DirectoryEntryInfo,
            IReadOnlyDictionary<string, string>,
            IReadOnlyDictionary<string, string>> handleChildDirectory,
        HashSet<string> allMarkerPatterns,
        ScanDirectoryIndex? cachedIndex)
    {
        _fileSystem = fileSystem;
        _matcher = matcher;
        _scanProgress = scanProgress;
        _candidates = candidates;
        _warnings = warnings;
        _handleChildDirectory = handleChildDirectory;
        _allMarkerPatterns = allMarkerPatterns;
        if (cachedIndex is null)
        {
            return;
        }

        foreach (var entry in cachedIndex.Directories)
        {
            var path = PathText.Normalize(entry.Path);
            if (path.Length > 0)
            {
                _cachedDirectories[path] = entry;
            }
        }
    }

    internal int DirectoriesVisited { get; private set; }

    /// <summary>The directory listing index captured during this run.</summary>
    internal ScanDirectoryIndex BuildIndex(string signature)
    {
        return new ScanDirectoryIndex
        {
            Signature = signature,
            Directories = _indexEntries.ToList(),
        };
    }

    /// <summary>Processes one chunk in traversal order without a thread pool.</summary>
    internal bool ProcessSequentialChunk(
        List<ScanDirectory> batch,
        int offset,
        int count,
        CancellationToken cancellationToken)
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

        return true;
    }

    /// <summary>Lists a chunk in parallel, then processes the listings one directory at a time.</summary>
    internal bool ProcessParallelChunk(
        List<ScanDirectory> batch,
        int offset,
        int count,
        CancellationToken cancellationToken)
    {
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
            _warnings.Add($"Cannot read '{current.Path}': {listing.AccessError}");
            return;
        }

        var localMarkers = _matcher.FindLocalMarkers(listing);
        var allMarkers = CandidateMatcher.MergeMarkers(current.AncestorMarkers, localMarkers);

        foreach (var entry in listing.Directories)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            _handleChildDirectory(current, entry, localMarkers, allMarkers);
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
                MarkerPatterns = CandidateMatcher.SortedMarkerPatterns(localMarkers),
            });
        }
    }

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

        var allMarkers = CandidateMatcher.MergeMarkers(current.AncestorMarkers, localMarkers);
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
            _handleChildDirectory(current, entry, localMarkers, allMarkers);
        }

        _indexEntries.Add(new ScanDirectoryIndexEntry
        {
            Path = current.Path,
            LastWriteUtc = lastWriteUtc,
            Directories = cached.Directories,
            MarkerPatterns = CandidateMatcher.SortedMarkerPatterns(localMarkers),
        });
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
            ScanPhase.Discovering,
            DirectoriesVisited,
            _candidates.Count,
            current.RootPath,
            current.Path));
    }

    private readonly record struct DirectoryProbe(
        DateTime? LastWriteUtc,
        ScanDirectoryIndexEntry? CachedEntry,
        DirectoryListing? Listing);
}
