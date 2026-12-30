using System.IO;
using System.Security;
using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Lists the immediate children of one folder: subdirectories and files with their size and timestamp,
/// reporting an access error in the result instead of throwing.
/// </summary>
internal static class DirectoryLister
{
    internal static DirectoryListing ListDirectory(string path)
    {
        var normalized = PathText.Normalize(path);
        var directories = new List<DirectoryEntryInfo>();
        var files = new List<FileEntryInfo>();
        try
        {
            var info = new DirectoryInfo(normalized);
            if (!info.Exists)
            {
                return new DirectoryListing(normalized, directories, files, "Directory not found.");
            }

            foreach (var entry in info.EnumerateFileSystemInfos("*", DirectoryChecks.ImmediateEntries))
            {
                try
                {
                    if (entry is DirectoryInfo directory)
                    {
                        directories.Add(new DirectoryEntryInfo(
                            directory.FullName,
                            directory.Name,
                            DirectoryChecks.IsReparsePoint(directory),
                            directory.LastWriteTimeUtc));
                    }
                    else if (entry is FileInfo file)
                    {
                        files.Add(new FileEntryInfo(file.FullName, file.Name, file.Length, file.LastWriteTimeUtc));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Entry vanished or is unreadable; skip it without failing the listing.
                }
            }

            return new DirectoryListing(normalized, directories, files, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new DirectoryListing(normalized, [], [], ex.Message);
        }
    }
}
