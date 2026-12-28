namespace DevCleaner.Domain;

/// <summary>
/// Outcome of a single external operation (recycle, archive move, export, permanent delete).
/// </summary>
public sealed record OperationResult
{
    /// <summary>True when the operation completed.</summary>
    public required bool Success { get; init; }

    /// <summary>Actionable reason when the operation did not succeed.</summary>
    public string? Error { get; init; }

    /// <summary>Creates a success result.</summary>
    public static OperationResult Ok() => new() { Success = true };

    /// <summary>Creates a failure result with a reason.</summary>
    public static OperationResult Fail(string error) => new() { Success = false, Error = error };
}
