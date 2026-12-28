using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>Per-item progress reported while a cleanup run executes.</summary>
public sealed record CleanupProgress(
    int Processed,
    int Total,
    string Path,
    ActionOutcome Outcome,
    string? Reason);
