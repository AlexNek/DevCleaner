using System.IO;

namespace DevCleaner.Installer.Services;

/// <summary>Filesystem implementation of <see cref="ILeftoverCleanupService"/>.</summary>
public sealed class LeftoverCleanupService : ILeftoverCleanupService
{
    private readonly IInstallLocationService _location;

    public LeftoverCleanupService(IInstallLocationService location)
    {
        _location = location;
    }

    public bool NeedsCleanup(string installFolder) => _location.IsApplicationPresent(installFolder);

    public LeftoverCleanupOutcome DeleteLeftovers(string installFolder, bool approved)
    {
        if (!approved)
            return new LeftoverCleanupOutcome.Declined();

        try
        {
            // A recursive delete must never run on a value Windows reads as a drive's current
            // directory, so the folder is resolved through the location rule first.
            Directory.Delete(_location.NormalizeFolder(installFolder), recursive: true);
            return new LeftoverCleanupOutcome.Deleted();
        }
        catch (Exception ex)
        {
            return new LeftoverCleanupOutcome.Failed(ex.Message);
        }
    }
}
