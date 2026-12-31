using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// The size, age and protection analysis boundary used by <see cref="ScanWorkflowHandler"/>;
/// implemented by <see cref="ScanEngine"/>.
/// </summary>
public interface IScanEngine
{
    /// <summary>
    /// Analyzes the discovered candidates, reporting final findings and scan progress
    /// incrementally and stopping when cancelled.
    /// </summary>
    Task<AnalysisResult> AnalyzeAsync(
        IReadOnlyList<Finding> candidates,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        ProtectionLevel protectionLevel,
        int ageThresholdDays,
        DateTime nowUtc,
        IProgress<Finding>? progress,
        IProgress<ScanProgress>? scanProgress,
        int directoriesVisited,
        CancellationToken cancellationToken);
}
