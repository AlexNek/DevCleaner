using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>One immediate entry of a folder shown in the investigation content browser.</summary>
public sealed record FolderContentEntry
{
    /// <summary>Normalized full path of the entry.</summary>
    public required string Path { get; init; }

    /// <summary>Entry name.</summary>
    public required string Name { get; init; }

    /// <summary>True for a directory entry.</summary>
    public bool IsDirectory { get; init; }

    /// <summary>True when the entry is a reparse point (never followed).</summary>
    public bool IsReparsePoint { get; init; }

    /// <summary>Measured size in bytes for files and measured directories; null when unavailable.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>Measured file count for directories; null for files or when unavailable.</summary>
    public int? FileCount { get; init; }

    /// <summary>Last-write time in UTC.</summary>
    public DateTime? LastWriteUtc { get; init; }

    /// <summary>True when the directory size is a lower bound because some contents were unreadable.</summary>
    public bool IsSizeIncomplete { get; init; }
}
