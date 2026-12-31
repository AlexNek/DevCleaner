using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The warning-chip and bulk-decision commands of the findings list: toggling the warning filter, applying
/// a decision to the multi-selection, and the eligible/shown select-all flows. The commands and their
/// can-execute guards stay on the view model; the bodies live here.
/// </summary>
public sealed class FindingsBulkActions(
    FindingsViewModel owner,
    FindingsDecisionCoordinator coordinator,
    FindingsDecisionEditing editing)
{
    public void ToggleWarningFilter(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        var trimmed = key.Trim();
        owner.Filter.WarningFilter = string.Equals(owner.Filter.WarningFilter, trimmed, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : trimmed;
    }

    public void ClearWarningFilter()
    {
        owner.Filter.WarningFilter = string.Empty;
    }

    public void ApplyBulk(CleanupDecision decision)
    {
        var targets = owner.Rows.Selected.ToList();
        var updated = coordinator.ApplyBulk(targets.Select(row => row.Finding).ToList(), decision);
        editing.ApplyUpdatedFindings(updated);
    }

    /// <summary>Bulk decisions act on selected rows, so the command is enabled only while rows are selected.</summary>
    public bool CanApplyBulk() => owner.Rows.SelectedCount > 0;

    public void SelectAllEligible()
        => editing.ApplyUpdatedFindings(coordinator.SelectAllEligible(owner.Rows.Visible.Select(row => row.Finding).ToList()));

    public void DeselectAll()
        => editing.ApplyUpdatedFindings(coordinator.DeselectAll(owner.Rows.Visible.Select(row => row.Finding).ToList()));

    /// <summary>Asks the view to select every row currently listed so a bulk decision applies to them.</summary>
    public void SelectAllShown() => owner.RaiseSelectAllShown();

    public bool CanSelectAllShown() => owner.Rows.Visible.Count > 0;
}
