using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>Internal result of the discovery phase (before size and age analysis).</summary>
internal sealed record DiscoveryResult(
    List<Finding> Candidates,
    List<string> Warnings,
    int DirectoriesVisited,
    bool WasCancelled);
