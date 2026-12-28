using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>Outcome of applying a decision in bulk to several findings.</summary>
public sealed record BulkDecisionResult
{
    /// <summary>All findings after the bulk application (in their original order).</summary>
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    /// <summary>The profile after the bulk application.</summary>
    public required Profile Profile { get; init; }

    /// <summary>Per-finding denial messages for decisions that were rejected.</summary>
    public IReadOnlyList<string> Denied { get; init; } = [];
}
