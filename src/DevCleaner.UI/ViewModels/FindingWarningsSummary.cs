namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Groups the warnings of a finding group into review categories with finding counts.
/// Path-specific details stay inside the category so hundreds of blocked rows collapse into one chip.
/// </summary>
internal static class FindingWarningsSummary
{
    public const string ProtectedContentCategory = "Blocked: protected content";
    public const string ReparsePointCategory = "Blocked: reparse point";
    public const string MixedContentCategory = "Mixed content";
    public const string UnverifiedOutputCategory = "No build output recognized";

    /// <summary>Warning categories shown inline before the banner collapses the rest behind Show all.</summary>
    public const int CollapsedLimit = 2;

    public static string GetCategoryKey(string warning)
    {
        var trimmed = warning.Trim();
        if (trimmed.StartsWith(ProtectedContentCategory, StringComparison.OrdinalIgnoreCase))
        {
            return ProtectedContentCategory;
        }

        if (trimmed.StartsWith(ReparsePointCategory, StringComparison.OrdinalIgnoreCase))
        {
            return ReparsePointCategory;
        }

        if (trimmed.StartsWith(MixedContentCategory, StringComparison.OrdinalIgnoreCase))
        {
            return MixedContentCategory;
        }

        if (trimmed.StartsWith(UnverifiedOutputCategory, StringComparison.OrdinalIgnoreCase))
        {
            return UnverifiedOutputCategory;
        }

        return trimmed;
    }

    public static bool MatchesCategory(string warning, string categoryKey)
    {
        if (string.IsNullOrWhiteSpace(warning) || string.IsNullOrEmpty(categoryKey))
        {
            return false;
        }

        return string.Equals(GetCategoryKey(warning), categoryKey, StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<FindingWarningCategory> Summarize(IEnumerable<FindingRowViewModel> rows)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var samples = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var warning in row.Finding.Warnings)
            {
                if (string.IsNullOrWhiteSpace(warning))
                {
                    continue;
                }

                var key = GetCategoryKey(warning);
                if (!seen.Add(key))
                {
                    continue;
                }

                counts[key] = counts.TryGetValue(key, out var count) ? count + 1 : 1;
                samples.TryAdd(key, warning.Trim());
            }
        }

        return counts
            .Select(pair => new FindingWarningCategory(
                pair.Key,
                GetDisplayText(pair.Key),
                pair.Value,
                samples[pair.Key]))
            .OrderByDescending(category => category.FindingCount)
            .ThenBy(category => category.Text, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static int CountFindingsWithWarnings(IEnumerable<FindingRowViewModel> rows)
    {
        return rows.Count(row => row.Finding.Warnings.Any(warning => !string.IsNullOrWhiteSpace(warning)));
    }

    public static string Compact(int findingsWithWarnings, int categoryCount)
    {
        if (findingsWithWarnings == 0 || categoryCount == 0)
        {
            return string.Empty;
        }

        var findings = findingsWithWarnings == 1 ? "1 finding" : $"{findingsWithWarnings:N0} findings";
        var kinds = categoryCount == 1 ? "category" : "categories";
        return $"Warnings — {findings} with warnings, {categoryCount:N0} {kinds}. "
            + "Click a warning to filter the rows.";
    }

    private static string GetDisplayText(string key)
    {
        if (key.StartsWith("Unconfirmed:", StringComparison.OrdinalIgnoreCase))
        {
            var semicolon = key.IndexOf(';');
            if (semicolon > 0)
            {
                return key[..semicolon].TrimEnd();
            }
        }

        return key;
    }
}
