using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Decision workflow: validates explicit decisions against the safety invariants, records
/// the decision on the finding and persists Exclude decisions as profile exclusions.
/// Suggestions are never applied automatically.
/// </summary>
public sealed class DecideHandler
{
    private readonly IProfileStore _profileStore;

    public DecideHandler(IProfileStore profileStore)
    {
        _profileStore = profileStore;
    }

    /// <summary>Validates whether a decision may be applied to a finding under the profile.</summary>
    public DecisionValidation Validate(Finding finding, CleanupDecision decision, Profile profile)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(profile);
        return DecisionPolicy.Validate(finding, decision, profile.AllowPermanentDeletion);
    }

    /// <summary>Applies one explicit decision; an Exclude decision persists the path in the profile.</summary>
    public DecisionApplyResult Apply(Finding finding, CleanupDecision decision, Profile profile)
    {
        var validation = Validate(finding, decision, profile);
        if (!validation.IsAllowed)
        {
            return new DecisionApplyResult { Finding = finding, Profile = profile, Error = validation.Reason };
        }

        if (decision == CleanupDecision.Exclude)
        {
            return ApplyExclude(finding, profile);
        }

        var updated = decision == CleanupDecision.Keep
            ? finding with { Decision = decision, Status = finding.Status == FindingStatus.Excluded ? FindingStatus.Discovered : finding.Status }
            : finding with { Decision = decision };
        return new DecisionApplyResult { Finding = updated, Profile = profile };
    }

    /// <summary>
    /// Applies one decision in bulk; denied items keep their previous decision and are reported.
    /// A finding marked Keep is never changed to Recycle Bin or Delete permanently in bulk.
    /// </summary>
    public BulkDecisionResult ApplyBulk(IReadOnlyList<Finding> findings, CleanupDecision decision, Profile profile)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(profile);

        var updated = new List<Finding>(findings.Count);
        var denied = new List<string>();
        var exclusions = new List<string>();

        foreach (var finding in findings)
        {
            var (applied, denial, excluded) = ApplyOne(finding, decision, profile);
            updated.Add(applied);
            if (denial is not null)
            {
                denied.Add(denial);
            }

            if (excluded)
            {
                exclusions.Add(finding.Path);
            }
        }

        var updatedProfile = profile;
        if (exclusions.Count > 0)
        {
            updatedProfile = profile with { Exclusions = MergeExclusions(profile.Exclusions, exclusions) };
            _profileStore.SaveProfile(updatedProfile);
        }

        return new BulkDecisionResult
        {
            Findings = updated,
            Profile = updatedProfile,
            Denied = denied,
        };
    }

    /// <summary>
    /// Decides one finding of a bulk apply: a denied finding keeps its previous decision and reports why;
    /// an excluded finding also feeds the profile's exclusion list.
    /// </summary>
    private (Finding Applied, string? Denial, bool Excluded) ApplyOne(Finding finding, CleanupDecision decision, Profile profile)
    {
        var validation = Validate(finding, decision, profile);
        if (!validation.IsAllowed)
        {
            return (finding, $"{finding.Path}: {validation.Reason}", false);
        }

        if (IsBulkDeletionOfKeepMarked(finding, decision))
        {
            return (finding, $"{finding.Path}: {KeepBulkDeletionReason}", false);
        }

        if (decision == CleanupDecision.Exclude)
        {
            return (finding with { Decision = decision, Status = FindingStatus.Excluded }, null, true);
        }

        var applied = decision == CleanupDecision.Keep
            ? finding with { Decision = decision, Status = finding.Status == FindingStatus.Excluded ? FindingStatus.Discovered : finding.Status }
            : finding with { Decision = decision };
        return (applied, null, false);
    }

    /// <summary>Selects every eligible finding for its suggested decision; warnings stay untouched.</summary>
    public IReadOnlyList<Finding> SelectAllEligible(IReadOnlyList<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        return findings
            .Select(finding => finding.IsEligibleForBulkSelection
                ? finding with { Decision = finding.SuggestedDecision }
                : finding)
            .ToList();
    }

    /// <summary>Resets discoverable findings back to Keep.</summary>
    public IReadOnlyList<Finding> DeselectAll(IReadOnlyList<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        return findings
            .Select(finding => finding.Status == FindingStatus.Discovered && finding.Decision != CleanupDecision.Keep
                ? finding with { Decision = CleanupDecision.Keep }
                : finding)
            .ToList();
    }

    private DecisionApplyResult ApplyExclude(Finding finding, Profile profile)
    {
        var exclusions = MergeExclusions(profile.Exclusions, [finding.Path]);
        var updatedProfile = profile with { Exclusions = exclusions };
        _profileStore.SaveProfile(updatedProfile);
        return new DecisionApplyResult
        {
            Finding = finding with { Decision = CleanupDecision.Exclude, Status = FindingStatus.Excluded },
            Profile = updatedProfile,
        };
    }

    private const string KeepBulkDeletionReason =
        "Marked Keep — a Keep-marked finding cannot be changed to Recycle Bin or Delete permanently in bulk; change it individually.";

    /// <summary>A Keep mark is never overwritten by a bulk deletion; the user changes it one finding at a time.</summary>
    private static bool IsBulkDeletionOfKeepMarked(Finding finding, CleanupDecision decision)
    {
        return finding.Decision == CleanupDecision.Keep
            && decision is CleanupDecision.Recycle or CleanupDecision.DeletePermanently;
    }

    private static IReadOnlyList<string> MergeExclusions(IReadOnlyList<string> existing, IReadOnlyList<string> additions)
    {
        var merged = existing.ToList();
        foreach (var addition in additions)
        {
            if (!merged.Any(entry => string.Equals(entry, addition, StringComparison.OrdinalIgnoreCase)))
            {
                merged.Add(addition);
            }
        }

        return merged;
    }
}
