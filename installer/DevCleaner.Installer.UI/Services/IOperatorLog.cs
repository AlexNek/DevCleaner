namespace DevCleaner.Installer.Services;

/// <summary>
/// The operator channel of the update flow that drives this Setup exe: one appended
/// line per call. Diagnostic only — a failed write never affects the installer.
/// </summary>
public interface IOperatorLog
{
    void Append(string line);
}
