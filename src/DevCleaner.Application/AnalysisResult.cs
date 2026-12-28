using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>Internal result of the asynchronous size, age and protection analysis.</summary>
internal sealed record AnalysisResult(
    IReadOnlyList<Finding> Findings,
    bool WasCancelled);
