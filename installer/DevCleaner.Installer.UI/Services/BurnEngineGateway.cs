using WixToolset.BootstrapperApplicationApi;

namespace DevCleaner.Installer.Services;

/// <summary>
/// The single implementation of <see cref="IBurnEngineGateway"/>. It holds the engine
/// reference, maps <see cref="InstallerAction"/> onto Burn's <c>LaunchAction</c>, and
/// forwards the inbound callbacks it is handed by <see cref="IBurnEventSource"/>.
/// </summary>
public sealed class BurnEngineGateway : IBurnEngineGateway
{
    private readonly IEngine _engine;

    public BurnEngineGateway(IEngine engine, IBurnEventSource events)
    {
        _engine = engine;

        events.DetectComplete += OnDetectComplete;
        events.DetectRelatedBundle += OnDetectRelatedBundle;
        events.DetectRelatedMsiPackage += OnDetectRelatedMsiPackage;
        events.PlanComplete += OnPlanComplete;
        events.ApplyBegin += OnApplyBegin;
        events.ApplyComplete += OnApplyComplete;
        events.ExecuteProgress += OnExecuteProgress;
    }

    public event Action<DetectionResult>? DetectComplete;
    public event Action<RelatedBundleDetected>? DetectRelatedBundle;
    public event Action<RelatedMsiPackageDetected>? DetectRelatedMsiPackage;
    public event Action<PlanCompleted>? PlanComplete;
    public event Action<ApplyStarted>? ApplyBegin;
    public event Action<ApplyCompleted>? ApplyComplete;
    public event Action<ExecuteProgress>? ExecuteProgress;

    public void Detect() => _engine.Detect();

    public void Plan(InstallerAction action) => _engine.Plan(ToLaunchAction(action));

    public void Apply(IntPtr ownerHandle) => _engine.Apply(ownerHandle);

    public void Quit(int exitCode) => _engine.Quit(exitCode);

    /// <summary>Writes a bundle variable; never formatted, exactly as the callers use it.</summary>
    public void SetVariableString(string name, string value) =>
        _engine.SetVariableString(name, value, formatted: false);

    public void SetVariableNumeric(string name, long value) => _engine.SetVariableNumeric(name, value);

    public string? GetVariableString(string name)
    {
        try
        {
            return _engine.GetVariableString(name);
        }
        catch
        {
            // Variable not defined yet.
            return null;
        }
    }

    public long? GetVariableNumeric(string name)
    {
        try
        {
            return _engine.GetVariableNumeric(name);
        }
        catch
        {
            // Variable not defined.
            return null;
        }
    }

    /// <summary>
    /// Reads a bundle variable as text, expanding the reference rather than the
    /// value: the declared default of a formatted variable is resolved when the
    /// reference is expanded, while a value a registry search wrote is a plain
    /// string handed back untouched - so a folder named with brackets
    /// ("D:\Apps\DevCleaner [Tools]") is used as the path it is instead of being
    /// read as a set of variable references, which would point at a folder
    /// without them. Returns null for a variable that is absent or empty.
    /// </summary>
    public string? ReadVariable(string name)
    {
        try
        {
            var value = _engine.FormatString($"[{name}]");
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
        catch
        {
            // Variable not defined.
            return null;
        }
    }

    private void OnDetectComplete(DetectionResult result) => DetectComplete?.Invoke(result);

    private void OnDetectRelatedBundle(RelatedBundleDetected detected) =>
        DetectRelatedBundle?.Invoke(detected);

    private void OnDetectRelatedMsiPackage(RelatedMsiPackageDetected detected) =>
        DetectRelatedMsiPackage?.Invoke(detected);

    private void OnPlanComplete(PlanCompleted result) => PlanComplete?.Invoke(result);

    private void OnApplyBegin(ApplyStarted started) => ApplyBegin?.Invoke(started);

    private void OnApplyComplete(ApplyCompleted result) => ApplyComplete?.Invoke(result);

    private void OnExecuteProgress(ExecuteProgress progress) => ExecuteProgress?.Invoke(progress);

    /// <summary>Maps the installer's action onto the Burn value it stands for.</summary>
    private static LaunchAction ToLaunchAction(InstallerAction action) => action switch
    {
        InstallerAction.Install => LaunchAction.Install,
        InstallerAction.Repair => LaunchAction.Repair,
        InstallerAction.Uninstall => LaunchAction.Uninstall,
        InstallerAction.UpdateReplace => LaunchAction.UpdateReplace,
        InstallerAction.Modify => LaunchAction.Modify,
        InstallerAction.Layout => LaunchAction.Layout,
        InstallerAction.Cache => LaunchAction.Cache,
        InstallerAction.UnsafeUninstall => LaunchAction.UnsafeUninstall,
        InstallerAction.UpdateReplaceEmbedded => LaunchAction.UpdateReplaceEmbedded,
        _ => LaunchAction.Install,
    };
}
