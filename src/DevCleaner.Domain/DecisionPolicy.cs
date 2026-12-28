namespace DevCleaner.Domain;

/// <summary>
/// Validates explicit decisions against the safety invariants: protected content, embedded
/// reparse points, inaccessible folders, unfinished analysis and opt-in permanent deletion.
/// </summary>
public static class DecisionPolicy
{
    /// <summary>True for decisions that act on the filesystem (move or delete).</summary>
    public static bool IsActDecision(CleanupDecision decision)
    {
        return decision is CleanupDecision.Archive or CleanupDecision.Recycle or CleanupDecision.DeletePermanently;
    }

    /// <summary>Validates a decision for a single finding.</summary>
    public static DecisionValidation Validate(Finding finding, CleanupDecision decision, bool allowPermanentDeletion)
    {
        if (decision is CleanupDecision.Keep or CleanupDecision.Exclude)
        {
            return DecisionValidation.Allow();
        }

        if (finding.ContainsProtectedContent)
        {
            return DecisionValidation.Deny(
                $"Blocked: candidate contains protected content ({finding.ProtectedContentDetail}); it is never partially cleaned.");
        }

        if (finding.ContainsReparsePoint)
        {
            return DecisionValidation.Deny(
                $"Blocked: candidate contains a reparse point ({finding.ReparsePointDetail}); uncertain targets are skipped.");
        }

        if (finding.Status == FindingStatus.Inaccessible)
        {
            return DecisionValidation.Deny("Candidate could not be read during scanning and cannot be acted on.");
        }

        if (finding.Status is not (FindingStatus.Discovered or FindingStatus.Excluded))
        {
            return DecisionValidation.Deny($"Finding status '{finding.Status}' does not allow an act decision.");
        }

        if (!finding.IsFullyAnalyzed)
        {
            return DecisionValidation.Deny("Candidate has not finished analysis yet; wait for size estimation to complete.");
        }

        if (decision == CleanupDecision.DeletePermanently && !allowPermanentDeletion)
        {
            return DecisionValidation.Deny("Permanent deletion is disabled for this profile.");
        }

        return DecisionValidation.Allow();
    }
}
