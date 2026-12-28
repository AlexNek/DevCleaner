using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Detects overly broad roots (a drive root, the user profile or a mixed personal archive)
/// and reports a warning explaining why the root is overly broad.
/// </summary>
public sealed class BroadRootAnalyzer
{
    private const int MixedArchiveFolderThreshold = 20;
    private const int MixedArchiveLooseFileThreshold = 30;

    private readonly IFileSystemEnumerator _fileSystem;
    private readonly ISystemEnvironment _environment;

    public BroadRootAnalyzer(IFileSystemEnumerator fileSystem, ISystemEnvironment environment)
    {
        _fileSystem = fileSystem;
        _environment = environment;
    }

    /// <summary>Analyzes all configured roots and returns one warning per overly broad root.</summary>
    public IReadOnlyList<RootWarning> Analyze(Profile profile)
    {
        return Analyze(profile, CancellationToken.None);
    }

    /// <summary>
    /// Analyzes all configured roots and returns one warning per overly broad root,
    /// stopping when cancelled.
    /// </summary>
    public IReadOnlyList<RootWarning> Analyze(Profile profile, CancellationToken cancellationToken)
    {
        var warnings = new List<RootWarning>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in profile.Roots)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var path = PathText.Normalize(root.Path);
            if (path.Length == 0 || !PathText.IsAbsolute(path) || !seen.Add(path))
            {
                continue;
            }

            var warning = AnalyzeRoot(path);
            if (warning is not null)
            {
                warnings.Add(warning);
            }
        }

        return warnings;
    }

    private RootWarning? AnalyzeRoot(string rootPath)
    {
        var messages = new List<string>();
        if (PathText.IsFilesystemRoot(rootPath))
        {
            messages.Add(
                $"Root '{rootPath}' is an entire drive; scanning it may take a long time and surface unrelated matches.");
        }

        var userProfile = PathText.Normalize(_environment.GetUserProfilePath());
        if (userProfile.Length > 0
            && (PathText.EqualsPath(rootPath, userProfile) || PathText.IsWithin(rootPath, userProfile)))
        {
            messages.Add(
                $"Root '{rootPath}' is the user profile or contains it; it mixes many unrelated folders.");
        }

        if (!_fileSystem.DirectoryExists(rootPath))
        {
            return messages.Count > 0
                ? new RootWarning(rootPath, string.Join(' ', messages))
                : null;
        }

        var listing = _fileSystem.ListDirectory(rootPath);
        if (listing.AccessError is not null)
        {
            return new RootWarning(
                rootPath,
                $"Root '{rootPath}' could not be read: {listing.AccessError}");
        }

        var folderCount = listing.Directories.Count(directory => !directory.IsReparsePoint);
        if (folderCount > MixedArchiveFolderThreshold && listing.Files.Count > MixedArchiveLooseFileThreshold)
        {
            messages.Add(
                $"Root '{rootPath}' looks like a mixed personal archive ({folderCount} top-level folders, "
                + $"{listing.Files.Count} loose files); consider narrowing the scan.");
        }

        if (messages.Count == 0)
        {
            return null;
        }

        return new RootWarning(rootPath, string.Join(' ', messages));
    }
}
