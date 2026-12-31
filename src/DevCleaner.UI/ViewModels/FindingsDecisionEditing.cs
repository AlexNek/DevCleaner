using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The decision-editing chain of the findings list: age-based staleness, the per-row decision callback,
/// applying one decision or a batch of updated findings through the coordinator, and the actionable
/// count/size the summary reads. Reached through the view model's kept public names.
/// </summary>
public sealed class FindingsDecisionEditing(
    FindingsViewModel owner,
    FindingsDecisionCoordinator coordinator,
    Func<int> ageThresholdDays)
{
    private int _actionableCount;
    private long _actionableSizeBytes;

    /// <summary>Number of findings currently marked for an action.</summary>
    public int ActionableCount => _actionableCount;

    /// <summary>Total size of the findings currently marked for an action.</summary>
    public long ActionableSizeBytes => _actionableSizeBytes;

    public bool IsStale(Finding finding)
        => SuggestionPolicy.IsStale(finding.LastWriteUtc, DateTime.UtcNow, ageThresholdDays());

    public void OnDecisionChanged(FindingRowViewModel row, CleanupDecision decision)
        => ApplyDecision(row, row.Finding, decision);

    public Finding ApplyDecision(FindingRowViewModel row, Finding finding, CleanupDecision decision)
    {
        var updated = coordinator.Apply(finding, decision);
        owner.Rows.ReplaceFinding(row, updated);
        owner.Overview.RefreshRollups();
        owner.RefreshFilter();
        owner.RaiseFindingsMutated();
        return updated;
    }

    public void ApplyUpdatedFindings(IReadOnlyList<Finding> updated)
    {
        var byPath = updated.ToDictionary(finding => finding.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var row in owner.Rows.All)
        {
            if (byPath.TryGetValue(row.Path, out var finding))
            {
                owner.Rows.ReplaceFinding(row, finding);
            }
        }

        owner.Overview.RefreshRollups();
        owner.RefreshFilter();
        owner.RaiseFindingsMutated();
    }

    public void AdjustActionable(Finding finding, int sign)
    {
        if (IsActionable(finding))
        {
            _actionableCount += sign;
            _actionableSizeBytes += sign * (finding.SizeBytes ?? 0);
        }
    }

    public void ResetActionable()
    {
        _actionableCount = 0;
        _actionableSizeBytes = 0;
    }

    private static bool IsActionable(Finding finding)
        => DecisionPolicy.IsActDecision(finding.Decision) && finding.Status == FindingStatus.Discovered;
}
