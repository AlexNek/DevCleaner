namespace DevCleaner.Domain;

/// <summary>
/// Result of validating whether a decision may be applied to a finding.
/// </summary>
public sealed record DecisionValidation(bool IsAllowed, string? Reason)
{
    /// <summary>Decision is allowed.</summary>
    public static DecisionValidation Allow() => new(true, null);

    /// <summary>Decision is not allowed, with the reason.</summary>
    public static DecisionValidation Deny(string reason) => new(false, reason);
}
