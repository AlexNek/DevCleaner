namespace DevCleaner.Application;

/// <summary>Listing of a folder's immediate contents for investigation.</summary>
public sealed record FolderContentsResult
{
    /// <summary>Normalized path that was listed.</summary>
    public required string Path { get; init; }

    /// <summary>Immediate entries (directories first, then files).</summary>
    public IReadOnlyList<FolderContentEntry> Entries { get; init; } = [];

    /// <summary>Access error when the folder could not be read; null on success.</summary>
    public string? AccessError { get; init; }
}
