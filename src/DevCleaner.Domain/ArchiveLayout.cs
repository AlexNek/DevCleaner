namespace DevCleaner.Domain;

/// <summary>
/// Archive destination layout and validation. Archived findings keep their relative path
/// under the archive root beneath a per-root folder: &lt;archive&gt;\&lt;root&gt;\&lt;relative&gt;.
/// </summary>
public static class ArchiveLayout
{
    /// <summary>
    /// Computes the archive destination for a candidate, or null when the candidate is not
    /// strictly inside the root.
    /// </summary>
    public static string? GetDestination(string? archiveRoot, string? rootPath, string? candidatePath)
    {
        var normalizedArchive = PathText.Normalize(archiveRoot);
        if (normalizedArchive.Length == 0)
        {
            return null;
        }

        var relative = PathText.GetRelativePath(rootPath, candidatePath);
        if (string.IsNullOrEmpty(relative))
        {
            return null;
        }

        var rootLeaf = PathText.SanitizeSegment(PathText.GetLeaf(rootPath));
        return PathText.Combine(PathText.Combine(normalizedArchive, rootLeaf), relative);
    }

    /// <summary>
    /// Validates the archive location against the configured roots. Returns an explanation
    /// when the location is refused, or null when it is acceptable.
    /// </summary>
    public static string? ValidateArchiveLocation(
        string? archiveRoot,
        IReadOnlyList<RootConfiguration> roots,
        IReadOnlyList<string> exclusions)
    {
        var archive = PathText.Normalize(archiveRoot);
        if (archive.Length == 0)
        {
            return null;
        }

        if (!PathText.IsAbsolute(archive))
        {
            return "Archive directory must be an absolute path.";
        }

        if (PathText.IsFilesystemRoot(archive))
        {
            return "Archive directory must not be a filesystem root.";
        }

        foreach (var root in roots)
        {
            var normalizedRoot = PathText.Normalize(root.Path);
            if (normalizedRoot.Length == 0)
            {
                continue;
            }

            if (PathText.IsSameOrWithin(archive, normalizedRoot))
            {
                return $"Archive directory cannot be the scanned root itself or a parent of it ('{normalizedRoot}').";
            }

            if (PathText.IsWithin(normalizedRoot, archive)
                && !ExclusionMatcher.IsExcluded(archive, normalizedRoot, exclusions))
            {
                return $"Archive directory is inside scanned root '{normalizedRoot}' but is not excluded; "
                    + "add it to exclusions or choose another location.";
            }
        }

        return null;
    }

    /// <summary>
    /// True when the archive and the source root sit on the same volume, meaning a move
    /// reorganizes files but does not free disk space.
    /// </summary>
    public static bool IsSameVolume(ISystemEnvironment environment, string? archiveRoot, string? sourceRootPath)
    {
        var archiveVolume = environment.GetVolumeRoot(PathText.Normalize(archiveRoot));
        var sourceVolume = environment.GetVolumeRoot(PathText.Normalize(sourceRootPath));
        return archiveVolume.Length > 0
            && string.Equals(archiveVolume, sourceVolume, StringComparison.OrdinalIgnoreCase);
    }
}
