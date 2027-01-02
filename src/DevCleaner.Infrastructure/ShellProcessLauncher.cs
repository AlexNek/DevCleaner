using System.Diagnostics;

namespace DevCleaner.Infrastructure;

/// <summary>
/// The production launcher: hands the descriptor straight to the operating shell.
/// </summary>
internal sealed class ShellProcessLauncher : IShellProcessLauncher
{
    public void Launch(ProcessStartInfo startInfo)
    {
        // The returned Process is deliberately dropped. ShellExecute launches hand off to an existing
        // explorer.exe or browser process and report null even though the window did open, so treating a
        // null result as a failure would tell the user an open had failed when it had not.
        Process.Start(startInfo);
    }
}
