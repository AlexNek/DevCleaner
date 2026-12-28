namespace DevCleaner.Domain;

/// <summary>
/// Evaluates exact-path and relative-path pattern exclusions, plus the automatically
/// excluded archive directory.
/// </summary>
public static class ExclusionMatcher
{
    /// <summary>
    /// True when the candidate is excluded for the given root. An exclusion is either an
    /// absolute path (that path and everything beneath it) or a documented relative-path
    /// pattern matched against the candidate's path relative to the root.
    /// </summary>
    public static bool IsExcluded(
        string? candidatePath,
        string? rootPath,
        IReadOnlyList<string> exclusions,
        string? archiveDirectory = null)
    {
        if (exclusions.Count == 0 && string.IsNullOrWhiteSpace(archiveDirectory))
        {
            return false;
        }

        var normalizedCandidate = PathText.Normalize(candidatePath);
        var normalizedRoot = PathText.Normalize(rootPath);
        if (normalizedCandidate.Length == 0 || normalizedRoot.Length == 0)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(archiveDirectory))
        {
            var archive = PathText.Normalize(archiveDirectory);
            if (archive.Length > 0 && PathText.IsSameOrWithin(archive, normalizedCandidate))
            {
                return true;
            }
        }

        var relative = PathText.GetRelativePath(normalizedRoot, normalizedCandidate);
        foreach (var raw in exclusions)
        {
            if (MatchesEntry(raw, normalizedCandidate, relative))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when a single exclusion entry excludes the candidate.</summary>
    public static bool MatchesEntry(string? entry, string? candidatePath, string? relativePath)
    {
        var pattern = entry?.Trim();
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }

        var normalizedCandidate = PathText.Normalize(candidatePath);
        if (IsAbsoluteEntry(pattern))
        {
            var normalizedEntry = PathText.Normalize(pattern);
            return PathText.IsSameOrWithin(normalizedEntry, normalizedCandidate);
        }

        return relativePath is not null && RelativePathPattern.Matches(pattern, relativePath);
    }

    /// <summary>True when the entry is an absolute path rather than a relative pattern.</summary>
    public static bool IsAbsoluteEntry(string entry)
    {
        return (entry.Length >= 3 && char.IsLetter(entry[0]) && entry[1] == ':' && (entry[2] == '\\' || entry[2] == '/'))
            || entry.StartsWith(@"\\", StringComparison.Ordinal);
    }
}
