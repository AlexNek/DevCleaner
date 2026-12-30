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
            Directory.Delete(installFolder, recursive: true);
            return new LeftoverCleanupOutcome.Deleted();
        }
        catch (Exception ex)
        {
            return new LeftoverCleanupOutcome.Failed(ex.Message);
        }
    }
}
