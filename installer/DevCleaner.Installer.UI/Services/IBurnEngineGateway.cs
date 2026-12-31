namespace DevCleaner.Installer.Services;

/// <summary>
/// Outbound seam over the Burn engine. Exposes exactly the engine calls the installer
/// uses, each named after the Burn call it wraps, and re-raises <see cref="IBurnEventSource"/>'s
/// callbacks as plain events. It is the only view-model-facing type that reaches the engine,
/// so no <c>ViewModels\</c> type names <c>IEngine</c>, a Burn event-args type or Burn's
/// <c>LaunchAction</c>.
/// </summary>
public interface IBurnEngineGateway
{
    event Action<DetectionResult>? DetectComplete;
    event Action<RelatedBundleDetected>? DetectRelatedBundle;
    event Action<RelatedMsiPackageDetected>? DetectRelatedMsiPackage;
    event Action<PlanCompleted>? PlanComplete;
    event Action<ApplyStarted>? ApplyBegin;
    event Action<ApplyCompleted>? ApplyComplete;
    event Action<ExecuteProgress>? ExecuteProgress;

    void Detect();

    void Plan(InstallerAction action);

    void Apply(IntPtr ownerHandle);

    void Quit(int exitCode);

    void SetVariableString(string name, string value);

    void SetVariableNumeric(string name, long value);

    /// <summary>Reads a declared variable; <see langword="null"/> when it is undefined.</summary>
    string? GetVariableString(string name);

    /// <summary>Reads a declared numeric variable; <see langword="null"/> when it is undefined.</summary>
    long? GetVariableNumeric(string name);

    /// <summary>
    /// Reads a bundle variable as text by expanding the reference rather than the value,
    /// which keeps brackets in a folder name literal. Null for an absent or empty value.
    /// </summary>
    string? ReadVariable(string name);
}
