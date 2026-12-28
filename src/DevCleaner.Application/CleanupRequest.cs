using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Input for a cleanup run: the active profile, settings, the findings with their decisions
/// and whether the user acknowledged permanent deletion separately.
/// </summary>
public sealed record CleanupRequest
{
    /// <summary>Active profile (roots, exclusions, archive directory, permanent-deletion opt-in).</summary>
    public required Profile Profile { get; init; }

    /// <summary>User settings (default archive directory, history retention).</summary>
    public required UserSettings Settings { get; init; }

    /// <summary>Findings with explicit user decisions.</summary>
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    /// <summary>True only when the user explicitly acknowledged permanent deletion.</summary>
    public bool PermanentDeletionAcknowledged { get; init; }
}
