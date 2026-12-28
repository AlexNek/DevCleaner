namespace DevCleaner.Domain;

/// <summary>
/// Cached discovery listing per profile: directories that were successfully listed with the
/// last-write time they had when listed, plus the marker patterns matched directly inside.
/// Used to skip re-listing unchanged directories on the next scan.
/// </summary>
public sealed record ScanDirectoryIndex
{
    /// <summary>Fingerprint of the discovery inputs; a mismatch invalidates the index.</summary>
    public string Signature { get; init; } = string.Empty;

    /// <summary>Cached directory listings in traversal order.</summary>
    public IReadOnlyList<ScanDirectoryIndexEntry> Directories { get; init; } = [];
}

/// <summary>Cached listing of one directory: its last-write time, child folders and local markers.</summary>
public sealed record ScanDirectoryIndexEntry
{
    /// <summary>Normalized absolute path of the listed directory.</summary>
    public required string Path { get; init; }

    /// <summary>Directory last-write time in UTC when the listing was captured.</summary>
    public DateTime LastWriteUtc { get; init; }

    /// <summary>Immediate subdirectories captured at that time.</summary>
    public IReadOnlyList<ScanDirectoryIndexChild> Directories { get; init; } = [];

    /// <summary>Marker patterns that matched a file directly inside the directory.</summary>
    public IReadOnlyList<string> MarkerPatterns { get; init; } = [];
}

/// <summary>One immediate child folder in a cached directory listing.</summary>
public sealed record ScanDirectoryIndexChild
{
    /// <summary>Child folder name.</summary>
    public required string Name { get; init; }

    /// <summary>True when the child is a reparse point (never descended or measured).</summary>
    public bool IsReparsePoint { get; init; }
}
