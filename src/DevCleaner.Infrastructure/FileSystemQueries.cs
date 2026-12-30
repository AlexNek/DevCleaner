using System.IO;
using System.Security;
using System.Text;
using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Single-item filesystem questions: does this path exist, when was this folder last written, and what
/// does the head of this text file say. Access errors come back as null, never as exceptions.
/// </summary>
internal static class FileSystemQueries
{
    internal static bool DirectoryExists(string path)
    {
        return Directory.Exists(path);
    }

    internal static bool FileExists(string path)
    {
        return File.Exists(path);
    }

    internal static DateTime? GetDirectoryLastWriteTimeUtc(string path)
    {
        var normalized = PathText.Normalize(path);
        try
        {
            var info = new DirectoryInfo(normalized);
            return info.Exists ? info.LastWriteTimeUtc : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }

    internal static string? ReadTextFile(string path, int maxLength)
    {
        if (maxLength <= 0)
        {
            return null;
        }

        var normalized = PathText.Normalize(path);
        try
        {
            if (!new FileInfo(normalized).Exists)
            {
                return null;
            }

            using var stream = new FileStream(
                normalized,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var buffer = new char[maxLength];
            var total = 0;
            while (total < maxLength)
            {
                var read = reader.Read(buffer, total, maxLength - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return new string(buffer, 0, total);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
