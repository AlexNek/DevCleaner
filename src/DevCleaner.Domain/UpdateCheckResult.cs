namespace DevCleaner.Domain;

/// <summary>Result of an update check.</summary>
public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    Version? Version,
    string? DownloadUrl,
    string? ChangelogUrl)
{
    /// <summary>Why the check could not complete, or null when it did.</summary>
    public string? ErrorMessage { get; init; }
}
