using DevCleaner.Installer.Services;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The outbound engine seam as a recording double that can also play Burn's callbacks.
/// It stands in for <see cref="BurnEngineGateway"/> so a test drives the view model or the
/// silent flow without an engine, and it records what the code under test asked for.
/// </summary>
public sealed class FakeGateway : IBurnEngineGateway
{
    public event Action<DetectionResult>? DetectComplete;
    public event Action<RelatedBundleDetected>? DetectRelatedBundle;
    public event Action<RelatedMsiPackageDetected>? DetectRelatedMsiPackage;
    public event Action<PlanCompleted>? PlanComplete;
    public event Action<ApplyStarted>? ApplyBegin;
    public event Action<ApplyCompleted>? ApplyComplete;
    public event Action<ExecuteProgress>? ExecuteProgress;

    public int DetectCalls { get; private set; }
    public List<InstallerAction> Planned { get; } = new();
    public List<IntPtr> AppliedTo { get; } = new();
    public List<int> QuitWith { get; } = new();
    public Dictionary<string, string> SetStrings { get; } = new();
    public Dictionary<string, long> SetNumerics { get; } = new();
    public Dictionary<string, string?> Variables { get; } = new();
    public Dictionary<string, long> Numerics { get; } = new();

    /// <summary>Answers of <see cref="ReadVariable"/>; an absent key answers null.</summary>
    public Dictionary<string, string?> Read { get; } = new();

    /// <summary>When set, <see cref="Apply"/> throws instead of recording, so a test can play a refused start.</summary>
    public string? ApplyThrows { get; set; }

    public void Detect() => DetectCalls++;

    public void Plan(InstallerAction action) => Planned.Add(action);

    public void Apply(IntPtr ownerHandle)
    {
        if (ApplyThrows is not null)
            throw new InvalidOperationException(ApplyThrows);
        AppliedTo.Add(ownerHandle);
    }

    public void Quit(int exitCode) => QuitWith.Add(exitCode);

    public void SetVariableString(string name, string value) => SetStrings[name] = value;

    public void SetVariableNumeric(string name, long value) => SetNumerics[name] = value;

    public string? GetVariableString(string name) => Variables.TryGetValue(name, out var value) ? value : null;

    public long? GetVariableNumeric(string name) => Numerics.TryGetValue(name, out var value) ? value : null;

    public string? ReadVariable(string name) => Read.TryGetValue(name, out var value) ? value : null;

    public void Raise(DetectionResult result) => DetectComplete?.Invoke(result);

    public void Raise(RelatedBundleDetected detected) => DetectRelatedBundle?.Invoke(detected);

    public void Raise(RelatedMsiPackageDetected detected) => DetectRelatedMsiPackage?.Invoke(detected);

    public void Raise(PlanCompleted result) => PlanComplete?.Invoke(result);

    public void Raise(ApplyStarted started) => ApplyBegin?.Invoke(started);

    public void Raise(ApplyCompleted result) => ApplyComplete?.Invoke(result);

    public void Raise(ExecuteProgress progress) => ExecuteProgress?.Invoke(progress);
}

/// <summary>
/// Burn's callback surface as a test double: raises the seam's own events, so
/// <see cref="BurnEngineGateway"/> can be exercised without a bootstrapper application.
/// </summary>
public sealed class FakeBurnEventSource : IBurnEventSource
{
    public event Action<DetectionResult>? DetectComplete;
    public event Action<RelatedBundleDetected>? DetectRelatedBundle;
    public event Action<RelatedMsiPackageDetected>? DetectRelatedMsiPackage;
    public event Action<PlanCompleted>? PlanComplete;
    public event Action<ApplyStarted>? ApplyBegin;
    public event Action<ApplyCompleted>? ApplyComplete;
    public event Action<ExecuteProgress>? ExecuteProgress;

    public void Raise(DetectionResult result) => DetectComplete?.Invoke(result);

    public void Raise(RelatedBundleDetected detected) => DetectRelatedBundle?.Invoke(detected);

    public void Raise(RelatedMsiPackageDetected detected) => DetectRelatedMsiPackage?.Invoke(detected);

    public void Raise(PlanCompleted result) => PlanComplete?.Invoke(result);

    public void Raise(ApplyStarted started) => ApplyBegin?.Invoke(started);

    public void Raise(ApplyCompleted result) => ApplyComplete?.Invoke(result);

    public void Raise(ExecuteProgress progress) => ExecuteProgress?.Invoke(progress);
}
