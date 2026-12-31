using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>Result of the asynchronous size, age and protection analysis.</summary>
public sealed record AnalysisResult(
    IReadOnlyList<Finding> Findings,
    bool WasCancelled);
