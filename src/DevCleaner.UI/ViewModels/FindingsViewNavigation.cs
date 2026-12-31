using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The decision-review navigation of the findings list: entering a review from a chart decision, switching
/// the active view without recording a preference, and leaving the review when the Decision filter changes
/// elsewhere. The command stays on the view model; the review state lives here.
/// </summary>
public sealed class FindingsViewNavigation(FindingsViewModel owner, FindingsDecisionCoordinator coordinator)
{
    private bool _isReviewingDecision;

    /// <summary>Shows the findings at one decision in the table so they can be reviewed or corrected.</summary>
    public void ReviewDecision(string? decisionLabel)
    {
        if (string.IsNullOrWhiteSpace(decisionLabel))
        {
            return;
        }

        owner.Filter.DecisionFilter = decisionLabel;
        _isReviewingDecision = true;
        NavigateToView(charts: false);
        var keepLabel = DisplayFormat.DecisionLabel(CleanupDecision.Keep);
        coordinator.ReportStatus(string.Equals(decisionLabel, keepLabel, StringComparison.OrdinalIgnoreCase)
            ? $"Showing {owner.Rows.Visible.Count:N0} findings at Keep — a Keep mark is never changed to Recycle Bin or Delete permanently in bulk; change each finding's Decision individually."
            : $"Showing {owner.Rows.Visible.Count:N0} findings at {decisionLabel} — select them and apply a decision to change them.");
    }

    /// <summary>Changes the active view without recording a view preference, for navigation such as a decision review.</summary>
    public void NavigateToView(bool charts)
    {
        if (owner.ShowChartsFlag == charts)
        {
            return;
        }

        owner.ShowChartsFlag = charts;
        owner.NotifyShowChartsChanged();
    }

    /// <summary>Ends the decision review as soon as the Decision filter is changed from outside the review.</summary>
    public void OnFilterPropertyChanged(string? propertyName)
    {
        if (propertyName == nameof(FindingsFilter.DecisionFilter))
        {
            _isReviewingDecision = false;
        }
    }

    /// <summary>Leaves the decision review and restores the unfiltered overview before the chart is shown.</summary>
    public void EndDecisionReview()
    {
        if (!_isReviewingDecision)
        {
            return;
        }

        _isReviewingDecision = false;
        owner.Filter.DecisionFilter = FindingsFilter.AllDecisions;
        coordinator.ReportStatus("Back to the chart overview; Decision filter reset to all decisions.");
    }
}
