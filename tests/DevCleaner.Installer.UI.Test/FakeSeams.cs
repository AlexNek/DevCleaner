using DevCleaner.Installer.Services;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// Prompt double: answers are set per prompt, and every prompt records the path or message it
/// was shown, so a test can tell which of the eleven prompts the code reached and in what order.
/// </summary>
public sealed class FakeDialogs : IInstallerDialogs
{
    public IntPtr MainWindowHandle { get; set; } = new(0x1234);
    public bool ConfirmCancelAnswer { get; set; } = true;
    public bool ConfirmUninstallAnswer { get; set; } = true;
    public bool ConfirmDeleteLeftoversAnswer { get; set; } = true;
    public InstallerPromptChoice OverwriteAnswer { get; set; } = InstallerPromptChoice.Yes;
    public string? BrowseAnswer { get; set; }

    public List<string> Shown { get; } = new();
    public List<(string Folder, string Message)> DeleteFailures { get; } = new();
    public List<string> Warnings { get; } = new();

    public bool ConfirmCancel()
    {
        Shown.Add("ConfirmCancel");
        return ConfirmCancelAnswer;
    }

    public bool ConfirmUninstall()
    {
        Shown.Add("ConfirmUninstall");
        return ConfirmUninstallAnswer;
    }

    public bool ConfirmDeleteLeftovers(string installFolder)
    {
        Shown.Add($"ConfirmDeleteLeftovers:{installFolder}");
        return ConfirmDeleteLeftoversAnswer;
    }

    public InstallerPromptChoice ConfirmOverwriteInstallFolder(string installFolder)
    {
        Shown.Add($"ConfirmOverwriteInstallFolder:{installFolder}");
        return OverwriteAnswer;
    }

    public void NotifyDeleteFailed(string installFolder, string message)
    {
        Shown.Add($"NotifyDeleteFailed:{installFolder}");
        DeleteFailures.Add((installFolder, message));
    }

    public void NotifyRelatedBundleNotFound() => Shown.Add("NotifyRelatedBundleNotFound");

    public void NotifyInstallFolderIsRoot(string installFolder) =>
        Shown.Add($"NotifyInstallFolderIsRoot:{installFolder}");

    public void NotifyUninstallerStartFailed(string message)
    {
        Shown.Add("NotifyUninstallerStartFailed");
        Warnings.Add(message);
    }

    public void NotifyUninstallerNotStarted() => Shown.Add("NotifyUninstallerNotStarted");

    public void NotifyWarning(string message)
    {
        Shown.Add("NotifyWarning");
        Warnings.Add(message);
    }

    public string? BrowseFolder(string title, string initialFolder)
    {
        Shown.Add($"BrowseFolder:{title}:{initialFolder}");
        return BrowseAnswer;
    }
}

/// <summary>Maintenance double. Nothing here starts a process or opens a registry key.</summary>
public sealed class FakeMaintenance : IMaintenanceService
{
    /// <summary>Answer of <see cref="GetRelatedBundleUninstallCommand"/>.</summary>
    public string? UninstallCommand { get; set; }

    /// <summary>Answer of <see cref="RunUninstallerAsync"/>.</summary>
    public InstallerUninstallResult UninstallerResult { get; set; } = new InstallerUninstallResult.Started(0);

    /// <summary>Answer of <see cref="RunMsiExecAsync"/>.</summary>
    public int MsiExecExitCode { get; set; }

    /// <summary>Answer of <see cref="ReadExeVersion"/>.</summary>
    public string ExeVersion { get; set; } = "9.9.9";

    public List<string?> CommandQueries { get; } = new();
    public List<(string File, string Arguments)> UninstallerRuns { get; } = new();
    public List<string> MsiExecRuns { get; } = new();
    public List<string> ExeVersionReads { get; } = new();

    public string? GetRelatedBundleUninstallCommand(string? relatedBundleId)
    {
        CommandQueries.Add(relatedBundleId);
        return UninstallCommand;
    }

    // Pure string work, so the double delegates to the real service instead of restating its rules.
    public (string File, string Arguments) SplitCommandLine(string command) =>
        new MaintenanceService().SplitCommandLine(command);

    public Task<InstallerUninstallResult> RunUninstallerAsync(string file, string arguments)
    {
        UninstallerRuns.Add((file, arguments));
        return Task.FromResult(UninstallerResult);
    }

    public Task<int> RunMsiExecAsync(string arguments)
    {
        MsiExecRuns.Add(arguments);
        return Task.FromResult(MsiExecExitCode);
    }

    public string ReadExeVersion(string exePath)
    {
        ExeVersionReads.Add(exePath);
        return ExeVersion;
    }
}

/// <summary>Leftover-cleanup double: the gate answer and the delete outcome are set by the test.</summary>
public sealed class FakeCleanup : ILeftoverCleanupService
{
    public bool NeedsCleanupAnswer { get; set; }
    public LeftoverCleanupOutcome Outcome { get; set; } = new LeftoverCleanupOutcome.Deleted();

    public List<string> Gates { get; } = new();
    public List<(string Folder, bool Approved)> Deletes { get; } = new();

    public bool NeedsCleanup(string installFolder)
    {
        Gates.Add(installFolder);
        return NeedsCleanupAnswer;
    }

    public LeftoverCleanupOutcome DeleteLeftovers(string installFolder, bool approved)
    {
        Deletes.Add((installFolder, approved));
        return Outcome;
    }
}

/// <summary>Launcher double — a test never starts a real program.</summary>
public sealed class FakeLauncher : ISystemLauncher
{
    /// <summary>When set, <see cref="LaunchDetached"/> throws this, so a test can play a refused start.</summary>
    public string? DetachedThrows { get; set; }

    public List<string> Launched { get; } = new();
    public List<string> Detached { get; } = new();

    public void LaunchInstalledApplication(string exePath) => Launched.Add(exePath);

    public void LaunchDetached(string exePath)
    {
        if (DetachedThrows is not null)
            throw new InvalidOperationException(DetachedThrows);
        Detached.Add(exePath);
    }
}

/// <summary>Location double: presence/existence come from sets a test fills with obviously-fake paths.</summary>
public sealed class FakeLocation : IInstallLocationService
{
    private static readonly InstallLocationService Paths = new();

    public string DefaultFolder { get; set; } = @"C:\Fake\DevCleaner";
    public HashSet<string> Present { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Existing { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> NonEmpty { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> OccupancyChecks { get; } = new();

    public string GetDefaultInstallFolder() => DefaultFolder;

    // Pure string work, so the double delegates to the real service instead of restating its rules.
    public string NormalizeFolder(string folder) => Paths.NormalizeFolder(folder);

    public string ApplicationExePath(string folder) => Paths.ApplicationExePath(folder);

    public bool IsApplicationPresent(string folder) => Present.Contains(ApplicationExePath(folder));

    public bool FolderExists(string folder) => Existing.Contains(folder);

    public bool IsRootFolder(string folder) => Paths.IsRootFolder(folder);

    public bool FolderExistsAndNonEmpty(string folder)
    {
        OccupancyChecks.Add(folder);
        return Existing.Contains(folder) && NonEmpty.Contains(folder);
    }
}

/// <summary>Log double that records the lines instead of writing the operator's temp file.</summary>
public sealed class FakeLog : IOperatorLog
{
    public List<string> Lines { get; } = new();

    public void Append(string line) => Lines.Add(line);
}
