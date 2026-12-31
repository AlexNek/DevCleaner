using System.Globalization;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The predicate that decides whether a finding row passes every active filter. It reads the filter's
/// public state only — the filter stays the owner of that state and of raising its <c>Changed</c> event.
/// </summary>
public sealed class FindingsFilterMatcher(FindingsFilter filter)
{
    private const long BytesPerMegabyte = 1024L * 1024L;

    /// <summary>True when the row satisfies every active filter.</summary>
    public bool Matches(FindingRowViewModel row)
    {
        var finding = row.Finding;
        return MatchesRoot(finding)
            && MatchesTemplate(finding)
            && MatchesWarning(finding)
            && MatchesDecision(finding)
            && MatchesStatus(finding)
            && MatchesAge(row)
            && MatchesSize(finding)
            && MatchesSearch(finding);
    }

    private bool MatchesRoot(Finding finding)
        => FilterEquals(filter.RootFilter, FindingsFilter.AllRoots, finding.RootPath);

    private bool MatchesTemplate(Finding finding)
        => FilterEquals(filter.TemplateFilter, FindingsFilter.AllTemplates, finding.TemplateName);

    private bool MatchesWarning(Finding finding)
        => filter.WarningFilter.Length == 0
            || finding.Warnings.Any(warning => FindingWarningsSummary.MatchesCategory(warning, filter.WarningFilter));

    private bool MatchesDecision(Finding finding)
        => FilterEquals(filter.DecisionFilter, FindingsFilter.AllDecisions, DisplayFormat.DecisionLabel(finding.Decision));

    private bool MatchesStatus(Finding finding)
        => FilterEquals(filter.StatusFilter, FindingsFilter.AllStatuses, DisplayFormat.StatusLabel(finding.Status));

    private bool MatchesAge(FindingRowViewModel row)
        => filter.AgeFilter switch
        {
            FindingsFilter.StaleAge => row.IsStale,
            FindingsFilter.RecentAge => !row.IsStale,
            _ => true,
        };

    private bool MatchesSize(Finding finding)
        => !TryGetMinSizeBytes(out var minBytes) || (finding.SizeBytes ?? 0) >= minBytes;

    private bool MatchesSearch(Finding finding)
    {
        if (string.IsNullOrWhiteSpace(filter.SearchText))
        {
            return true;
        }

        var search = filter.SearchText.Trim();
        return finding.Path.Contains(search, StringComparison.OrdinalIgnoreCase)
            || (finding.ProjectPath?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            || finding.TemplateName.Contains(search, StringComparison.OrdinalIgnoreCase)
            || finding.Warnings.Any(warning => warning.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    private bool TryGetMinSizeBytes(out long minBytes)
    {
        minBytes = 0;
        if (string.IsNullOrWhiteSpace(filter.MinSizeMbText))
        {
            return false;
        }

        if (!double.TryParse(filter.MinSizeMbText.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var megabytes)
            || megabytes <= 0)
        {
            return false;
        }

        minBytes = (long)(megabytes * BytesPerMegabyte);
        return true;
    }

    private static bool FilterEquals(string selected, string all, string value)
    {
        return string.Equals(selected, all, StringComparison.OrdinalIgnoreCase)
            || string.Equals(selected, value, StringComparison.OrdinalIgnoreCase);
    }
}
