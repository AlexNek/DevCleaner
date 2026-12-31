namespace DevCleaner.Application;

/// <summary>
/// The archive-space explanation <see cref="CleanupHandler"/> uses when building the confirmation
/// summary; implemented by <see cref="ArchiveHandler"/>.
/// </summary>
public interface IArchiveHandler
{
    /// <summary>
    /// Explains whether archiving frees space: same-volume moves only reorganize files, while a
    /// different-volume archive frees space on the source volume. Returns null when there is
    /// nothing to explain (no archive directory or no source roots).
    /// </summary>
    string? DescribeSpaceImpact(string? archiveDirectory, IReadOnlyList<string> sourceRootPaths);
}
