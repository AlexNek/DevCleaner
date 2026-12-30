using System.Diagnostics;
using Microsoft.Win32;

namespace DevCleaner.Installer.Services;

/// <summary>Machine-facing implementation of <see cref="IMaintenanceService"/>.</summary>
public sealed class MaintenanceService : IMaintenanceService
{
    public string? GetRelatedBundleUninstallCommand(string? relatedBundleId)
    {
        if (string.IsNullOrEmpty(relatedBundleId))
            return null;

        var keyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + relatedBundleId;
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            using var key = root.OpenSubKey(keyPath);
            if (key is null)
                continue;

            if (key.GetValue("QuietUninstallString") is string quiet && quiet.Length > 0)
                return quiet;
            if (key.GetValue("UninstallString") is string plain && plain.Length > 0)
                return plain + " /quiet /norestart";
        }

        return null;
    }

    public (string File, string Arguments) SplitCommandLine(string command)
    {
        command = command.Trim();
        if (command.StartsWith("\""))
        {
            var end = command.IndexOf('"', 1);
            if (end > 0)
                return (command[1..end], command[(end + 1)..].TrimStart());
        }

        var space = command.IndexOf(' ');
        return space < 0
            ? (command, string.Empty)
            : (command[..space], command[(space + 1)..]);
    }

    public async Task<InstallerUninstallResult> RunUninstallerAsync(string file, string arguments)
    {
        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo(file, arguments));
        }
        catch (Exception ex)
        {
            return new InstallerUninstallResult.Failed(ex.Message);
        }

        if (process is null)
            return new InstallerUninstallResult.NotStarted();

        using (process)
        {
            await process.WaitForExitAsync();
            return new InstallerUninstallResult.Started(process.ExitCode);
        }
    }

    /// <summary>
    /// Runs msiexec with the given arguments and waits for it to finish.
    /// UseShellExecute lets Windows show the UAC elevation prompt.
    /// </summary>
    public async Task<int> RunMsiExecAsync(string arguments)
    {
        var startInfo = new ProcessStartInfo("msiexec.exe", arguments)
        {
            UseShellExecute = true
        };

        using var process = Process.Start(startInfo);
        if (process is null)
            return -1;

        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    public string ReadExeVersion(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            var product = info.ProductVersion;
            if (!string.IsNullOrWhiteSpace(product))
            {
                // GitVersion appends "+Branch...Sha..." metadata -
                // show only the plain version part.
                var plus = product.IndexOf('+');
                if (plus > 0)
                    product = product[..plus];
                return product;
            }

            return info.FileVersion ?? "Unknown";
        }
        catch
        {
            return "Unknown";
        }
    }
}
