using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;

namespace DevCleaner.UI.Services;

/// <summary>
/// Applies per-row and bulk decisions through the decide workflow, persisting Exclude
/// exclusions and reporting denials and profile updates back to the main view model.
/// </summary>
public sealed class FindingsDecisionCoordinator
{
    private readonly DecideHandler _decideHandler;
    private readonly Func<Profile?> _getProfile;
    private readonly Action<Profile> _onProfileUpdated;
    private readonly Action<string> _reportStatus;

    public FindingsDecisionCoordinator(
        DecideHandler decideHandler,
        Func<Profile?> getProfile,
        Action<Profile> onProfileUpdated,
        Action<string> reportStatus)
    {
        _decideHandler = decideHandler;
        _getProfile = getProfile;
        _onProfileUpdated = onProfileUpdated;
        _reportStatus = reportStatus;
    }

    /// <summary>Applies one explicit decision; returns the updated finding (or the original with a report on denial).</summary>
    public Finding Apply(Finding finding, CleanupDecision decision)
    {
        var profile = _getProfile();
        if (profile is null)
        {
            _reportStatus("Select a profile before deciding.");
            return finding;
        }

        var result = _decideHandler.Apply(finding, decision, profile);
        if (!result.Applied)
        {
            _reportStatus($"Decision rejected for '{finding.Path}': {result.Error}");
            return finding;
        }

        if (!ReferenceEquals(result.Profile, profile))
        {
            _onProfileUpdated(result.Profile);
        }

        _reportStatus($"'{finding.Path}' marked as {DisplayFormat.DecisionLabel(decision)}.");
        return result.Finding;
    }

    /// <summary>Applies one decision to the selected findings, reporting denials and partial application.</summary>
    public IReadOnlyList<Finding> ApplyBulk(IReadOnlyList<Finding> targets, CleanupDecision decision)
    {
        if (targets.Count == 0)
        {
            _reportStatus("Select one or more findings in the list for a bulk decision.");
            return targets;
        }

        var profile = _getProfile();
        if (profile is null)
        {
            _reportStatus("Select a profile before deciding.");
            return targets;
        }

        var result = _decideHandler.ApplyBulk(targets, decision, profile);
        if (!ReferenceEquals(result.Profile, profile))
        {
            _onProfileUpdated(result.Profile);
        }

        var label = DisplayFormat.DecisionLabel(decision);
        var applied = targets.Count - result.Denied.Count;
        var message = CountChanged(targets, result.Findings) == 0 && result.Denied.Count == 0
            ? AlreadyMarkedMessage(targets.Count, label)
            : applied == 0
                ? DeniedMessage(targets.Count, result.Denied[0])
                : $"Applied '{label}' to {applied} of {targets.Count} selected findings.";
        if (applied > 0 && result.Denied.Count > 0)
        {
            message += $" {result.Denied.Count} denied, first: {result.Denied[0]}";
        }

        _reportStatus(message);
        return result.Findings;
    }

    private static int CountChanged(IReadOnlyList<Finding> before, IReadOnlyList<Finding> after)
    {
        var changed = 0;
        for (var index = 0; index < before.Count; index++)
        {
            if (before[index].Decision != after[index].Decision || before[index].Status != after[index].Status)
            {
                changed++;
            }
        }

        return changed;
    }

    private static string AlreadyMarkedMessage(int count, string label)
    {
        return count == 1
            ? $"The selected finding is already marked as '{label}'; nothing changed."
            : $"All {count:N0} selected findings are already marked as '{label}'; nothing changed.";
    }

    private static string DeniedMessage(int count, string firstReason)
    {
        return count == 1
            ? $"Nothing was applied: the selected finding was denied, first: {firstReason}"
            : $"Nothing was applied: all {count:N0} selected findings were denied, first: {firstReason}";
    }

    /// <summary>Reports a status message through the shared status callback.</summary>
    public void ReportStatus(string message)
    {
        _reportStatus(message);
    }

    /// <summary>Marks every eligible finding with its suggested decision and reports how many stayed unchanged.</summary>
    public IReadOnlyList<Finding> SelectAllEligible(IReadOnlyList<Finding> findings)
    {
        var updated = _decideHandler.SelectAllEligible(findings);
        var eligible = findings.Count(finding => finding.IsEligibleForBulkSelection);
        var skipped = findings.Count - eligible;
        var message = eligible == 0
            ? "No listed findings have a Recycle Bin or Move to Archive suggestion to mark; nothing was marked. "
              + "Select rows in the table and apply a decision to change them."
            : $"Marked {eligible:N0} of {findings.Count:N0} listed findings for action with their suggested decision; warnings remain visible.";
        if (eligible > 0 && skipped > 0)
        {
            message += $" {skipped:N0} stayed as they were (no Recycle/Archive suggestion): use the Decision filter to review them.";
        }

        _reportStatus(message);
        return updated;
    }

    /// <summary>Resets discoverable findings back to Keep.</summary>
    public IReadOnlyList<Finding> DeselectAll(IReadOnlyList<Finding> findings)
    {
        var updated = _decideHandler.DeselectAll(findings);
        _reportStatus("Reset the listed findings back to Keep; excluded findings stay excluded.");
        return updated;
    }
}
