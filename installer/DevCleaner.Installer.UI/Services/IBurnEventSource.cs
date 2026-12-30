namespace DevCleaner.Installer.Services;

/// <summary>
/// Inbound Burn seam, implemented by <c>DevCleanerBootstrapperApplication</c> — the one
/// type that names Burn's event args. It pushes the plain records below, keeping the two
/// thread models apart exactly as they are today: the wizard set is pushed from inside the
/// dispatcher hop, the silent set unmarshalled on Burn's own callback thread.
/// </summary>
public interface IBurnEventSource
{
    event Action<DetectionResult>? DetectComplete;
    event Action<RelatedBundleDetected>? DetectRelatedBundle;
    event Action<RelatedMsiPackageDetected>? DetectRelatedMsiPackage;
    event Action<PlanCompleted>? PlanComplete;
    event Action<ApplyStarted>? ApplyBegin;
    event Action<ApplyCompleted>? ApplyComplete;
    event Action<ExecuteProgress>? ExecuteProgress;
}
