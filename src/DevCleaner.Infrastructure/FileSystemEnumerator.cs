using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Filesystem queries over System.IO. Access errors are returned in results,
/// reparse points are never followed and protected content is reported rather than thrown.
/// Each query is implemented in its own type; this class only routes the interface to them.
/// </summary>
public sealed class FileSystemEnumerator : IFileSystemEnumerator
{
    public bool DirectoryExists(string path)
    {
        return FileSystemQueries.DirectoryExists(path);
    }

    public bool FileExists(string path)
    {
        return FileSystemQueries.FileExists(path);
    }

    public DateTime? GetDirectoryLastWriteTimeUtc(string path)
    {
        return FileSystemQueries.GetDirectoryLastWriteTimeUtc(path);
    }

    public string? ReadTextFile(string path, int maxLength)
    {
        return FileSystemQueries.ReadTextFile(path, maxLength);
    }

    public DirectoryListing ListDirectory(string path)
    {
        return DirectoryLister.ListDirectory(path);
    }

    public DirectoryMeasure MeasureDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? excludedDirectories = null)
    {
        return DirectoryTreeMeasurer.MeasureDirectory(path, check, cancellationToken, excludedDirectories);
    }

    public DirectoryMeasure VerifyDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken)
    {
        return DirectoryTreeVerifier.VerifyDirectory(path, check, cancellationToken);
    }

    public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
    {
        return LargestFileFinder.FindLargestFiles(rootPath, maxResults, cancellationToken);
    }
}
