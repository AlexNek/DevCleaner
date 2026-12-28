using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>One labelled value of a findings chart bucket.</summary>
public sealed record FindingChartSlice(string Key, string Label, double Value, int Count);

/// <summary>
/// Pure aggregation behind the findings overview charts: space by template and the
/// current decision breakdown. The same row set as the findings table is charted.
/// </summary>
public static class FindingsChartAggregator
{
    /// <summary>Number of template bars shown before the rest is folded into "Other".</summary>
    public const int MaxTemplateGroups = 6;

    /// <summary>Label of the bucket that collects templates beyond the top groups.</summary>
    public const string OtherLabel = "Other";

    private const string UnknownTemplateLabel = "Unknown";

    /// <summary>Groups the rows by template name, largest total size first, folding the tail into "Other".</summary>
    public static IReadOnlyList<FindingChartSlice> SpaceByTemplate(
        IEnumerable<FindingRowViewModel> rows,
        int maxGroups = MaxTemplateGroups)
    {
        var totals = new Dictionary<string, (long Size, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var key = string.IsNullOrWhiteSpace(row.TemplateName) ? UnknownTemplateLabel : row.TemplateName;
            var size = row.Finding.SizeBytes ?? 0;
            if (totals.TryGetValue(key, out var current))
            {
                totals[key] = (current.Size + size, current.Count + 1);
            }
            else
            {
                totals[key] = (size, 1);
            }
        }

        var ordered = totals
            .OrderByDescending(pair => pair.Value.Size)
            .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var slices = new List<FindingChartSlice>();
        long otherSize = 0;
        var otherCount = 0;
        for (var index = 0; index < ordered.Count; index++)
        {
            var (name, value) = ordered[index];
            if (index < maxGroups)
            {
                slices.Add(new FindingChartSlice(name, name, value.Size, value.Count));
            }
            else
            {
                otherSize += value.Size;
                otherCount += value.Count;
            }
        }

        if (otherCount > 0)
        {
            slices.Add(new FindingChartSlice(OtherLabel, OtherLabel, otherSize, otherCount));
        }

        return slices;
    }

    /// <summary>Counts the rows per explicit decision in the fixed decision order, omitting empty decisions.</summary>
    public static IReadOnlyList<FindingChartSlice> ByDecision(IEnumerable<FindingRowViewModel> rows)
    {
        var counts = new Dictionary<CleanupDecision, int>();
        foreach (var row in rows)
        {
            var decision = row.Finding.Decision;
            counts[decision] = counts.TryGetValue(decision, out var current) ? current + 1 : 1;
        }

        var slices = new List<FindingChartSlice>();
        foreach (var decision in Enum.GetValues<CleanupDecision>())
        {
            if (counts.TryGetValue(decision, out var count) && count > 0)
            {
                var label = DisplayFormat.DecisionLabel(decision);
                slices.Add(new FindingChartSlice(decision.ToString(), label, count, count));
            }
        }

        return slices;
    }
}
