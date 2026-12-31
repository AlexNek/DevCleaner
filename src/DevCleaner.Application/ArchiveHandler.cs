using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Archive configuration and destination checks: resolves the archive directory, validates
/// its location and explains same-volume versus cross-volume moves honestly.
/// </summary>
public sealed class ArchiveHandler : IArchiveHandler
{
    private readonly ISystemEnvironment _environment;

    public ArchiveHandler(ISystemEnvironment environment)
    {
        _environment = environment;
    }

    /// <summary>Resolves the effective archive directory (profile overrides settings).</summary>
    public static string? ResolveArchiveDirectory(Profile profile, UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(settings);
        return string.IsNullOrWhiteSpace(profile.ArchiveDirectory)
            ? settings.DefaultArchiveDirectory
            : profile.ArchiveDirectory;
    }

    /// <summary>Validates the archive directory location against roots and exclusions.</summary>
    public static string? ValidateLocation(Profile profile, UserSettings settings)
    {
        var archiveDirectory = ResolveArchiveDirectory(profile, settings);
        if (string.IsNullOrWhiteSpace(archiveDirectory))
        {
            return null;
        }

        return ArchiveLayout.ValidateArchiveLocation(archiveDirectory, profile.Roots, profile.Exclusions);
    }

    /// <summary>Computes the archive destination for a finding, or null when not inside its root.</summary>
    public static string? GetDestination(string archiveDirectory, Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return ArchiveLayout.GetDestination(archiveDirectory, finding.RootPath, finding.Path);
    }

    /// <summary>
    /// Explains whether archiving frees space: same-volume moves only reorganize files, while a
    /// different-volume archive frees space on the source volume.
    /// </summary>
    public string? DescribeSpaceImpact(string? archiveDirectory, IReadOnlyList<string> sourceRootPaths)
    {
        if (string.IsNullOrWhiteSpace(archiveDirectory) || sourceRootPaths.Count == 0)
        {
            return null;
        }

        var anyDifferent = sourceRootPaths.Any(root => !ArchiveLayout.IsSameVolume(_environment, archiveDirectory, root));
        return anyDifferent
            ? "The archive is on a different volume for at least one root: archiving frees space on that source volume."
            : "The archive is on the same volume as the scanned root(s): archiving reorganizes files but does not free disk space.";
    }
}
