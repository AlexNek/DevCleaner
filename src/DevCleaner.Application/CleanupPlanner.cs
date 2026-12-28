using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Resolves which findings are acted on in a cleanup run: outer findings cover nested ones,
/// so a selected outer folder is processed once and nested selections are recorded as skipped.
/// </summary>
internal static class CleanupPlanner
{
    /// <summary>
    /// Returns the actionable findings (marked with an act decision and still Discovered) sorted so
    /// outer folders come before nested ones, with nested selections marked as covered by their
    /// nearest selected outer ancestor. Findings already processed by an earlier run are left out.
    /// </summary>
    public static IReadOnlyList<PlannedAction> Plan(IReadOnlyList<Finding> findings)
    {
        var actionable = findings
            .Where(finding => DecisionPolicy.IsActDecision(finding.Decision) && finding.Status == FindingStatus.Discovered)
            .OrderBy(finding => finding.Path.Length)
            .ThenBy(finding => finding.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var outerPaths = new List<string>();
        var plan = new List<PlannedAction>(actionable.Count);
        foreach (var finding in actionable)
        {
            var covering = outerPaths.FirstOrDefault(outer => PathText.IsWithin(outer, finding.Path));
            plan.Add(new PlannedAction(finding, covering));
            if (covering is null)
            {
                outerPaths.Add(finding.Path);
            }
        }

        return plan;
    }
}
