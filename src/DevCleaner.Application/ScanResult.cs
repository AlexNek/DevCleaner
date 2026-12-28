using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Outcome of a discovery scan: findings (fully or partially analyzed), broad-root warnings,
/// general warnings and whether the scan was cancelled.
/// </summary>
public sealed record ScanResult
{
    /// <summary>Findings in discovery order; partially analyzed findings have <c>IsFullyAnalyzed=false</c>.</summary>
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    /// <summary>Overly broad root warnings with scoping suggestions.</summary>
    public IReadOnlyList<RootWarning> RootWarnings { get; init; } = [];

    /// <summary>General scan warnings such as unreadable folders.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>True when the scan was cancelled before completing.</summary>
    public bool WasCancelled { get; init; }

    /// <summary>Time the scan took from start to finish; zero when unknown (for example in an older saved session).</summary>
    public TimeSpan Elapsed { get; init; }
}
