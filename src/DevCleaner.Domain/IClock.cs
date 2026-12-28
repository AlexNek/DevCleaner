namespace DevCleaner.Domain;

/// <summary>
/// Abstraction over the system clock for deterministic history and audit timestamps.
/// </summary>
public interface IClock
{
    /// <summary>Current UTC time.</summary>
    DateTime UtcNow { get; }
}
