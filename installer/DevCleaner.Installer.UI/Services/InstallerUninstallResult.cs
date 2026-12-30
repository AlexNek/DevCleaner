namespace DevCleaner.Installer.Services;

/// <summary>
/// The three distinct outcomes of launching a resolved uninstaller command line.
/// Three cases because the launch has three reachable answers today: the start
/// throws, <c>Process.Start</c> returns null, or the process exits with a code.
/// </summary>
public abstract record InstallerUninstallResult
{
    private InstallerUninstallResult() { }

    /// <summary>The uninstaller ran; <see cref="Started.ExitCode"/> is its exit code.</summary>
    public sealed record Started(int ExitCode) : InstallerUninstallResult;

    /// <summary>Nothing was started (<c>Process.Start</c> returned no process).</summary>
    public sealed record NotStarted : InstallerUninstallResult;

    /// <summary>Starting threw; <see cref="Failed.Message"/> is the caught message as text.</summary>
    public sealed record Failed(string Message) : InstallerUninstallResult;
}
