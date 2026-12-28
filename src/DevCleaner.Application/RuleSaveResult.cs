namespace DevCleaner.Application;

/// <summary>Outcome of saving a user template or custom rule after validation.</summary>
public sealed record RuleSaveResult
{
    /// <summary>True when the rule passed validation and was saved.</summary>
    public required bool Saved { get; init; }

    /// <summary>Validation errors when the rule was rejected; empty on success.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Creates a successful save result.</summary>
    public static RuleSaveResult Ok() => new() { Saved = true };

    /// <summary>Creates a rejected save result with validation errors.</summary>
    public static RuleSaveResult Fail(IReadOnlyList<string> errors) => new() { Saved = false, Errors = errors };
}
