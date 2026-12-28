namespace DevCleaner.Domain;

/// <summary>
/// Persisted broad-root warning of a discovery session.
/// </summary>
public sealed record ScanSessionRootWarning
{
    /// <summary>Normalized root path the warning refers to.</summary>
    public required string RootPath { get; init; }

    /// <summary>Explanation of why the root is overly broad.</summary>
    public required string Message { get; init; }
}
