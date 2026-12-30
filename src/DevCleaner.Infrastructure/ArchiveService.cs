using System.IO;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Moves a finding into the archive directory as a whole. Existing destinations are reported
/// as collisions and never overwritten; cross-volume moves are staged as copy then delete
/// with best-effort rollback so no half-moved item is left in the archive.
/// </summary>
public sealed class ArchiveService : IArchiveService
{
    private readonly ILogger<ArchiveService> _logger;
    private readonly ISystemEnvironment _environment;

    public ArchiveService(ILogger<ArchiveService> logger, ISystemEnvironment environment)
    {
        _logger = logger;
        _environment = environment;
    }

    public ArchiveMoveResult Move(string sourcePath, string destinationPath)
    {
        var source = PathText.Normalize(sourcePath);
        var destination = PathText.Normalize(destinationPath);
        var problem = DescribeRequestProblem(source, destination, out var sourceIsDirectory);
        if (problem is not null)
        {
            return problem;
        }

        try
        {
            return PerformMove(source, destination, sourceIsDirectory);
        }
        catch (IOException ex) when (DestinationExists(destination))
        {
            _logger.LogWarning(ex, "Archive destination {Destination} already exists", destination);
            return ArchiveMoveResult.Collision();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Archiving {Source} to {Destination} failed", source, destination);
            return ArchiveMoveResult.Fail($"Archive move failed: {ex.Message}");
        }
    }

    /// <summary>Reports why the request cannot be attempted, or null when it may be; also resolves the source kind.</summary>
    private static ArchiveMoveResult? DescribeRequestProblem(string source, string destination, out bool sourceIsDirectory)
    {
        if (source.Length == 0 || destination.Length == 0)
        {
            sourceIsDirectory = false;
            return ArchiveMoveResult.Fail("Source or destination path is empty.");
        }

        if (!PathText.IsAbsolute(source) || !PathText.IsAbsolute(destination))
        {
            sourceIsDirectory = false;
            return ArchiveMoveResult.Fail("Archive source and destination must be absolute paths.");
        }

        if (PathText.IsSameOrWithin(source, destination))
        {
            sourceIsDirectory = false;
            return ArchiveMoveResult.Fail("Archive destination cannot be inside the source.");
        }

        sourceIsDirectory = Directory.Exists(source);
        var sourceIsFile = File.Exists(source);
        if (!sourceIsDirectory && !sourceIsFile)
        {
            return ArchiveMoveResult.Fail("Source no longer exists.");
        }

        return DestinationExists(destination) ? ArchiveMoveResult.Collision() : null;
    }

    /// <summary>Creates the parent folder, re-checks the collision, then moves or copies the source across.</summary>
    private ArchiveMoveResult PerformMove(string source, string destination, bool sourceIsDirectory)
    {
        var parent = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        if (DestinationExists(destination))
        {
            return ArchiveMoveResult.Collision();
        }

        if (ArchiveLayout.IsSameVolume(_environment, destination, source))
        {
            MoveOnSameVolume(source, destination, sourceIsDirectory);
        }
        else if (sourceIsDirectory)
        {
            MoveDirectoryAcrossVolumes(source, destination);
        }
        else
        {
            File.Copy(source, destination, overwrite: false);
            File.Delete(source);
        }

        return ArchiveMoveResult.Ok();
    }

    private static void MoveOnSameVolume(string source, string destination, bool sourceIsDirectory)
    {
        if (sourceIsDirectory)
        {
            Directory.Move(source, destination);
        }
        else
        {
            File.Move(source, destination);
        }
    }

    private static void MoveDirectoryAcrossVolumes(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        try
        {
            CopyTree(source, destination);
        }
        catch
        {
            TryDeleteTree(destination);
            throw;
        }

        Directory.Delete(source, recursive: true);
    }

    private static void CopyTree(string sourceDirectory, string destinationDirectory)
    {
        var info = new DirectoryInfo(sourceDirectory);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException($"Source contains a reparse point '{sourceDirectory}'; not moved.");
        }

        foreach (var file in info.EnumerateFiles())
        {
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException($"Source contains a reparse point '{file.FullName}'; not moved.");
            }

            file.CopyTo(Path.Combine(destinationDirectory, file.Name), overwrite: false);
        }

        foreach (var child in info.EnumerateDirectories())
        {
            var childDestination = Path.Combine(destinationDirectory, child.Name);
            Directory.CreateDirectory(childDestination);
            CopyTree(child.FullName, childDestination);
        }
    }

    private static void TryDeleteTree(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort rollback; the original failure is reported to the caller.
        }
    }

    private static bool DestinationExists(string destination)
    {
        return Directory.Exists(destination) || File.Exists(destination);
    }
}
