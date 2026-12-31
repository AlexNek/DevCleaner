using System.Diagnostics;
using System.IO;

namespace DevCleaner.Installer.Services;

/// <summary>Process-based implementation of <see cref="ISystemLauncher"/>.</summary>
public sealed class SystemLauncher : ISystemLauncher
{
    public void LaunchInstalledApplication(string exePath) =>
        Process.Start(new ProcessStartInfo
        {
            FileName = exePath,
            UseShellExecute = true
        });

    public void LaunchDetached(string exePath) =>
        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c start \"\" \"{exePath}\"",
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
            UseShellExecute = true,
            CreateNoWindow = true
        });
}
