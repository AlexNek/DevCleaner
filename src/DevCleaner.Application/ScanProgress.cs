namespace DevCleaner.Application;

/// <summary>Progress of a running scan, reported during discovery and analysis.</summary>
/// <param name="Phase">Current scan phase (<see cref="ScanPhase.Discovering"/> or <see cref="ScanPhase.Analyzing"/>).</param>
/// <param name="DirectoriesVisited">Number of directories visited so far.</param>
/// <param name="CandidatesFound">Number of candidates found so far.</param>
/// <param name="CurrentRoot">Root currently being processed, when known.</param>
/// <param name="CurrentPath">Path currently being processed, when known.</param>
public sealed record ScanProgress(
    ScanPhase Phase,
    int DirectoriesVisited,
    int CandidatesFound,
    string? CurrentRoot,
    string? CurrentPath);
