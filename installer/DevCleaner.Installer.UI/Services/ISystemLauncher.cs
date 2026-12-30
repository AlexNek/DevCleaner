namespace DevCleaner.Installer.Services;

/// <summary>
/// Starting another program. Two members because the wizard's launch and the silent
/// relaunch are not the same shape.
/// </summary>
public interface ISystemLauncher
{
    /// <summary>Shell-starts the installed application (the wizard's finish step).</summary>
    void LaunchInstalledApplication(string exePath);

    /// <summary>
    /// Starts an application fully detached from this process so it survives
    /// <c>engine.Quit</c> (the silent update flow's relaunch).
    /// </summary>
    void LaunchDetached(string exePath);
}
