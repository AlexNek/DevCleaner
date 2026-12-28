namespace DevCleaner.Domain;

/// <summary>
/// Explicit user decision for a finding. Keep is the default; every act decision is opt-in.
/// </summary>
public enum CleanupDecision
{
    /// <summary>Nothing changes; the finding remains listed.</summary>
    Keep,

    /// <summary>The path is persisted in the profile exclusions and never surfaces again for this root.</summary>
    Exclude,

    /// <summary>The finding is moved to the configured archive directory.</summary>
    Archive,

    /// <summary>The finding is sent to the Recycle Bin (the default deletion mode).</summary>
    Recycle,

    /// <summary>Permanent deletion; opt-in per profile and requires a separate acknowledgment.</summary>
    DeletePermanently,
}
