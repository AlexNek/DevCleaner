using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>Outcome of applying a decision to one finding.</summary>
public sealed record DecisionApplyResult
{
    /// <summary>The finding with its updated decision and status.</summary>
    public required Finding Finding { get; init; }

    /// <summary>The profile after the decision (exclusions may have been added for Exclude).</summary>
    public required Profile Profile { get; init; }

    /// <summary>Denial reason when the decision was rejected; null when applied.</summary>
    public string? Error { get; init; }

    /// <summary>True when the decision was applied.</summary>
    public bool Applied => Error is null;
}
