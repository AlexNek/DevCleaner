namespace DevCleaner.Installer.Services;

/// <summary>
/// The headless detect -&gt; plan -&gt; apply -&gt; quit sequence of a passive/quiet run,
/// entered with the owner handle and the mapped action the bootstrapper application
/// produced. It runs where Burn calls it: no dispatcher is named here, because the
/// silent path has never marshalled its callbacks.
/// </summary>
public sealed class SilentInstallerFlow
{
    private readonly IBurnEngineGateway _gateway;
    private readonly ISystemLauncher _launcher;
    private readonly IInstallLocationService _location;
    private readonly IOperatorLog _log;
    private readonly bool _relaunchAfterInstall;

    private IntPtr _ownerHandle;
    private InstallerAction _action;

    public SilentInstallerFlow(
        IBurnEngineGateway gateway,
        ISystemLauncher launcher,
        IInstallLocationService location,
        IOperatorLog log,
        bool relaunchAfterInstall)
    {
        _gateway = gateway;
        _launcher = launcher;
        _location = location;
        _log = log;
        _relaunchAfterInstall = relaunchAfterInstall;
    }

    /// <summary>Raised with the exit code the engine must quit with; the owner shuts its pump down first.</summary>
    public event Action<int>? Completed;

    public void Start(IntPtr ownerHandle, InstallerAction action)
    {
        _ownerHandle = ownerHandle;
        _action = action;

        _gateway.DetectComplete += OnDetectComplete;
        _gateway.PlanComplete += OnPlanComplete;
        _gateway.ApplyComplete += OnApplyComplete;

        _gateway.Detect();
    }

    private void OnDetectComplete(DetectionResult result)
    {
        if (!result.Succeeded)
        {
            Completed?.Invoke(result.Status);
            return;
        }

        _gateway.Plan(_action);
    }

    private void OnPlanComplete(PlanCompleted result)
    {
        if (result.Succeeded)
            _gateway.Apply(_ownerHandle);
        else
            Completed?.Invoke(result.Status);
    }

    private void OnApplyComplete(ApplyCompleted result)
    {
        _log.Append($"ApplyComplete status={result.Status} relaunch={_relaunchAfterInstall}");

        if (result.Succeeded && _relaunchAfterInstall)
            RelaunchApplication();

        Completed?.Invoke(result.Status);
    }

    /// <summary>
    /// Restarts the installed application after a successful silent update. Best-effort:
    /// failures never affect the installer exit code.
    /// </summary>
    private void RelaunchApplication()
    {
        try
        {
            var folder = _gateway.ReadVariable("InstallFolder") ?? string.Empty;
            var exePath = _location.ApplicationExePath(folder);
            var exists = _location.IsApplicationPresent(folder);

            _log.Append($"relaunch: folder='{folder}' exe='{exePath}' exists={exists}");

            if (string.IsNullOrEmpty(exePath) || !exists)
                return;

            _launcher.LaunchDetached(exePath);
            _log.Append("relaunch started via cmd.");
        }
        catch (Exception ex)
        {
            _log.Append($"relaunch ERROR: {ex}");
        }
    }
}
