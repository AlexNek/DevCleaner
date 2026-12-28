namespace DevCleaner.Domain;

/// <summary>
/// Outcome of an archive move. A collision is reported as a skip; existing archive content
/// is never overwritten.
/// </summary>
public sealed record ArchiveMoveResult
{
    /// <summary>True when the source was moved to the destination.</summary>
    public required bool Success { get; init; }

    /// <summary>True when the destination already existed; the move was skipped, not overwritten.</summary>
    public bool DestinationExists { get; init; }

    /// <summary>Actionable reason when the move did not succeed.</summary>
    public string? Error { get; init; }

    /// <summary>Creates a success result.</summary>
    public static ArchiveMoveResult Ok() => new() { Success = true };

    /// <summary>Creates a collision skip result.</summary>
    public static ArchiveMoveResult Collision() => new()
    {
        Success = false,
        DestinationExists = true,
        Error = "Archive destination already exists; skipped (existing archive content is never overwritten).",
    };

    /// <summary>Creates a failure result with a reason.</summary>
    public static ArchiveMoveResult Fail(string error) => new() { Success = false, Error = error };
}
