namespace DevCleaner.Domain;

/// <summary>
/// Filesystem queries used by discovery, investigation and cleanup revalidation.
/// Implemented in Infrastructure; the Domain and Application never call System.IO directly.
/// </summary>
public interface IFileSystemEnumerator
{
    /// <summary>Returns true when the directory exists.</summary>
    bool DirectoryExists(string path);

    /// <summary>Returns true when the file exists.</summary>
    bool FileExists(string path);

    /// <summary>Lists immediate subdirectories and files; access errors are returned, not thrown.</summary>
    DirectoryListing ListDirectory(string path);

    /// <summary>Returns the directory's last-write time in UTC, or null when it cannot be read.</summary>
    DateTime? GetDirectoryLastWriteTimeUtc(string path);

    /// <summary>Reads at most maxLength characters of a text file, or null when it cannot be read.</summary>
    string? ReadTextFile(string path, int maxLength);

    /// <summary>
    /// Recursively measures a candidate folder without following reparse points.
    /// <paramref name="check"/> selects which content classes count as protected content
    /// (version-control metadata is always protected; reparse points are always blocked).
    /// Directories listed in <paramref name="excludedDirectories"/> are skipped entirely
    /// (used for nested candidates that are measured on their own).
    /// </summary>
    DirectoryMeasure MeasureDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? excludedDirectories = null);

    /// <summary>
    /// Revalidates a candidate folder immediately before cleanup with the same protection rules,
    /// visit order and detail strings as <see cref="MeasureDirectory"/>, without classifying
    /// output evidence and without exclusions; <see cref="DirectoryMeasure.Evidence"/> is not populated.
    /// </summary>
    DirectoryMeasure VerifyDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken);

    /// <summary>Returns the largest files beneath a folder, largest first, without following reparse points.</summary>
    IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken);
}
