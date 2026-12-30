using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Decides whether a directory a traversal step walks into is a candidate: name and relative-pattern
/// matching against the enabled templates and custom rules, project-marker confirmation, the vendored
/// package-output guard and the scoring that picks the best match.
/// </summary>
internal sealed class CandidateMatcher
{
    private readonly HashSet<string> _allMarkerPatterns;
    private readonly MarkerPatternIndex _markerIndex;
    private readonly IReadOnlyList<CustomRule> _rules;
    private readonly HashSet<string> _candidateDirectoryNames;

    public CandidateMatcher(
        HashSet<string> allMarkerPatterns,
        MarkerPatternIndex markerIndex,
        IReadOnlyList<CustomRule> rules,
        HashSet<string> candidateDirectoryNames)
    {
        _allMarkerPatterns = allMarkerPatterns;
        _markerIndex = markerIndex;
        _rules = rules;
        _candidateDirectoryNames = candidateDirectoryNames;
    }

    /// <summary>
    /// The best match for a child directory, or null when its name is not a candidate name and no
    /// custom rule can match, or when it is vendored third-party package content.
    /// </summary>
    internal MatchCandidate? MatchChild(
        ScanDirectory current,
        string childPath,
        string name,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        if (_rules.Count == 0 && !_candidateDirectoryNames.Contains(name))
        {
            return null;
        }

        var match = MatchCandidateFor(current, childPath, name, localMarkers, allMarkers);
        return IsVendoredPackageOutput(current, match) ? null : match;
    }

    /// <summary>The marker patterns the listed files carry, mapped to the folder that holds them.</summary>
    internal Dictionary<string, string> FindLocalMarkers(DirectoryListing listing)
    {
        var markers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_allMarkerPatterns.Count == 0 || listing.Files.Count == 0)
        {
            return markers;
        }

        foreach (var file in listing.Files)
        {
            _markerIndex.CollectMatches(file.Name, listing.Path, markers);
        }

        return markers;
    }

    internal static IReadOnlyDictionary<string, string> MergeMarkers(
        IReadOnlyDictionary<string, string> ancestors,
        IReadOnlyDictionary<string, string> local)
    {
        if (local.Count == 0)
        {
            return ancestors;
        }

        var merged = new Dictionary<string, string>(ancestors, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in local)
        {
            merged[pair.Key] = pair.Value;
        }

        return merged;
    }

    internal static List<string> SortedMarkerPatterns(IReadOnlyDictionary<string, string> markers)
    {
        return markers.Keys.OrderBy(pattern => pattern, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// True when an evidence-required (generic-name) output candidate belongs to a vendored
    /// third-party package copied into another project's static-asset or dependency location
    /// (for example <c>wwwroot/plugins/ionicons/dist</c>). Such a folder is shipped package
    /// content, not build output of the scanned project, so it is not reported.
    /// </summary>
    private static bool IsVendoredPackageOutput(ScanDirectory current, MatchCandidate? match)
    {
        if (match?.Template?.RequiresOutputEvidence != true)
        {
            return false;
        }

        return current.AncestorMarkers.Values.Any(
            ancestor => VendoredPackagePolicy.IsVendoredLocation(ancestor, current.Path));
    }

    private MatchCandidate? MatchCandidateFor(
        ScanDirectory current,
        string childPath,
        string name,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        MatchCandidate? best = null;
        var bestScore = int.MinValue;

        foreach (var template in current.Templates)
        {
            var candidate = EvaluateTemplate(template, name, current.Path, localMarkers, allMarkers);
            if (candidate is null)
            {
                continue;
            }

            var score = Score(candidate, isTemplate: true);
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }

        if (_rules.Count > 0)
        {
            var relative = PathText.GetRelativePath(current.RootPath, childPath) ?? name;
            foreach (var rule in _rules)
            {
                var candidate = EvaluateRule(rule, name, relative, childPath, current.Path, localMarkers, allMarkers);
                if (candidate is null)
                {
                    continue;
                }

                var score = Score(candidate, isTemplate: false);
                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }
        }

        return best;
    }

    private static MatchCandidate? EvaluateTemplate(
        CleanupTemplate template,
        string name,
        string parentPath,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        if (!Contains(template.CandidateDirectoryNames, name) || Contains(template.ExcludedNames, name))
        {
            return null;
        }

        var marker = FindMarker(template.MarkerPatterns, template.Scope, localMarkers, allMarkers);
        if (template.IsBuiltIn && !marker.Confirmed)
        {
            return null;
        }

        var suggested = SuggestionPolicy.ForTemplate(template, marker.Confirmed, isStale: false);
        return new MatchCandidate(
            template,
            null,
            marker.Confirmed,
            marker.Pattern,
            marker.ProjectPath ?? parentPath,
            suggested);
    }

    private static MatchCandidate? EvaluateRule(
        CustomRule rule,
        string name,
        string relativePath,
        string childPath,
        string parentPath,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        if (!MatchesRuleName(rule, name, relativePath))
        {
            return null;
        }

        if (Contains(rule.ExcludedNames, name))
        {
            return null;
        }

        if (rule.ExcludedPaths.Any(entry => ExclusionMatcher.MatchesEntry(entry, childPath, relativePath)))
        {
            return null;
        }

        var marker = FindMarker(rule.RequiredProjectMarkers, rule.Scope, localMarkers, allMarkers);
        var suggested = SuggestionPolicy.ForRule(marker.Confirmed, isStale: false);
        return new MatchCandidate(
            null,
            rule,
            marker.Confirmed,
            marker.Pattern,
            marker.ProjectPath ?? parentPath,
            suggested);
    }

    private static bool MatchesRuleName(CustomRule rule, string name, string relativePath)
    {
        if (!string.IsNullOrWhiteSpace(rule.DirectoryName)
            && string.Equals(rule.DirectoryName, name, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(rule.RelativePathPattern)
            && RelativePathPattern.Matches(rule.RelativePathPattern, relativePath);
    }

    private static (bool Confirmed, string? Pattern, string? ProjectPath) FindMarker(
        IReadOnlyList<string> patterns,
        TemplateScope scope,
        IReadOnlyDictionary<string, string> localMarkers,
        IReadOnlyDictionary<string, string> allMarkers)
    {
        if (patterns.Count == 0)
        {
            return (true, null, null);
        }

        var source = scope == TemplateScope.DirectProjectChild ? localMarkers : allMarkers;
        foreach (var pattern in patterns)
        {
            if (source.TryGetValue(pattern, out var projectPath))
            {
                return (true, pattern, projectPath);
            }
        }

        return (false, null, null);
    }

    private static bool Contains(IReadOnlyList<string> values, string name)
    {
        return values.Any(value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
    }

    private static int Score(MatchCandidate candidate, bool isTemplate)
    {
        return (candidate.Confirmed ? 100 : 0)
            + (candidate.SuggestedDecision == CleanupDecision.Keep ? 0 : 10)
            + (isTemplate ? 1 : 0);
    }
}
