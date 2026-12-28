namespace DevCleaner.Domain;

/// <summary>
/// Computes suggestions only; suggestions are never applied automatically and the user
/// always decides. Confirmed regenerable artifacts suggest Delete to the Recycle Bin;
/// unconfirmed matches suggest Keep; stale non-artifact material suggests Archive.
/// </summary>
public static class SuggestionPolicy
{
    /// <summary>Suggestion for a finding matched by a template.</summary>
    public static CleanupDecision ForTemplate(CleanupTemplate template, bool confirmed, bool isStale)
    {
        if (!confirmed || template.SuggestedDecision == CleanupDecision.Keep)
        {
            return CleanupDecision.Keep;
        }

        if (isStale && !template.IsBuildArtifact)
        {
            return CleanupDecision.Archive;
        }

        return template.SuggestedDecision;
    }

    /// <summary>Suggestion for a finding matched by a custom rule.</summary>
    public static CleanupDecision ForRule(bool confirmed, bool isStale)
    {
        if (!confirmed)
        {
            return CleanupDecision.Keep;
        }

        return isStale ? CleanupDecision.Archive : CleanupDecision.Recycle;
    }

    /// <summary>True when the last write is at least the threshold age (0 disables staleness).</summary>
    public static bool IsStale(DateTime? lastWriteUtc, DateTime nowUtc, int ageThresholdDays)
    {
        if (lastWriteUtc is null || ageThresholdDays <= 0)
        {
            return false;
        }

        return (nowUtc - lastWriteUtc.Value).TotalDays >= ageThresholdDays;
    }
}
