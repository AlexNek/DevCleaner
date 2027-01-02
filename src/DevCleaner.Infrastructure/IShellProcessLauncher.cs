using System.Diagnostics;

namespace DevCleaner.Infrastructure;

/// <summary>
/// The seam <see cref="ShellService"/> uses to hand a start request to the operating system, so the argument
/// construction and the failure mapping are testable without launching anything.
/// </summary>
internal interface IShellProcessLauncher
{
    /// <summary>Starts the process the descriptor names; throws when the operating system refuses.</summary>
    void Launch(ProcessStartInfo startInfo);
}
