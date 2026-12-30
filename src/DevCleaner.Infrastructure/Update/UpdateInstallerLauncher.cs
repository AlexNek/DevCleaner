using System.Diagnostics;

using DevCleaner.Domain;

using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Starts a verified installer with the silent switches and then asks the application to shut down,
/// so the installer can replace files that are still in use.
/// </summary>
internal sealed class UpdateInstallerLauncher
{
    /// <summary>Silent switches for the installer, so setup does not ask interactive questions.</summary>
    private const string InstallerArguments = "/passive /norestart /relaunch";

    private readonly ILogger _logger;
    private readonly IApplicationLifetime _lifetime;
    private readonly Action<InstallProgressEventArgs> _reportProgress;

    internal UpdateInstallerLauncher(
        ILogger logger, IApplicationLifetime lifetime, Action<InstallProgressEventArgs> reportProgress)
    {
        _logger = logger;
        _lifetime = lifetime;
        _reportProgress = reportProgress;
    }

    internal async Task LaunchInstallerAsync(
        string installerPath, Action<ProcessStartInfo> launch, Func<Task> shutdown)
    {
        try
        {
            _reportProgress(new InstallProgressEventArgs(InstallProgressState.Launching));

            _logger.LogInformation(
                "Launching installer {InstallerPath} with arguments '{Arguments}'",
                installerPath,
                InstallerArguments);

            launch(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = InstallerArguments,
                UseShellExecute = true
            });
        }
        catch
        {
            UpdatePackageDownloader.TryDeleteInstaller(installerPath);
            throw;
        }

        // The installer has started — close the app so files can be replaced.
        await shutdown().ConfigureAwait(false);
    }

    internal Task ShutdownApplicationAsync()
    {
        _lifetime.Shutdown();
        return Task.CompletedTask;
    }
}
