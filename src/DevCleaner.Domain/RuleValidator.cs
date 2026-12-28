namespace DevCleaner.Domain;

/// <summary>
/// Validates user-authored templates and custom rules before they are saved. No DSL, script
/// or free-form command is accepted; rules match directories by name or relative pattern.
/// </summary>
public static class RuleValidator
{
    /// <summary>Validates a user template; returns human-readable errors (empty when valid).</summary>
    public static IReadOnlyList<string> Validate(CleanupTemplate template)
    {
        var errors = new List<string>();
        RequireText(errors, "Name", template.Name);
        if (template.CandidateDirectoryNames.Count == 0)
        {
            errors.Add("A template needs at least one candidate directory name.");
        }

        ValidateSegmentList(errors, "Candidate directory name", template.CandidateDirectoryNames);
        ValidatePatternList(errors, "Marker pattern", template.MarkerPatterns);
        ValidateSegmentList(errors, "Excluded name", template.ExcludedNames);
        return errors;
    }

    /// <summary>Validates a custom rule; returns human-readable errors (empty when valid).</summary>
    public static IReadOnlyList<string> Validate(CustomRule rule)
    {
        var errors = new List<string>();
        RequireText(errors, "Name", rule.Name);
        var hasDirectory = !string.IsNullOrWhiteSpace(rule.DirectoryName);
        var hasPattern = !string.IsNullOrWhiteSpace(rule.RelativePathPattern);
        if (hasDirectory == hasPattern)
        {
            errors.Add("A rule must define exactly one of: an exact directory name or a relative-path pattern.");
        }

        if (hasDirectory)
        {
            ValidateSegment(errors, "Directory name", rule.DirectoryName!);
        }

        if (hasPattern)
        {
            ValidateRelativePattern(errors, "Relative-path pattern", rule.RelativePathPattern!);
        }

        ValidatePatternList(errors, "Required project marker", rule.RequiredProjectMarkers);
        ValidateSegmentList(errors, "Excluded name", rule.ExcludedNames);
        foreach (var excluded in rule.ExcludedPaths)
        {
            if (string.IsNullOrWhiteSpace(excluded))
            {
                errors.Add("Excluded paths cannot be empty.");
            }
            else if (!ExclusionMatcher.IsAbsoluteEntry(excluded.Trim()))
            {
                ValidateRelativePattern(errors, "Excluded relative-path pattern", excluded);
            }
        }

        return errors;
    }

    private static void ValidateSegmentList(List<string> errors, string label, IReadOnlyList<string> values)
    {
        foreach (var value in values)
        {
            ValidateSegment(errors, label, value);
        }
    }

    private static void ValidateSegment(List<string> errors, string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{label} cannot be empty.");
            return;
        }

        if (value.IndexOfAny(['\\', '/']) >= 0)
        {
            errors.Add($"{label} '{value}' must be a single directory name without path separators.");
        }
    }

    private static void ValidatePatternList(List<string> errors, string label, IReadOnlyList<string> patterns)
    {
        foreach (var pattern in patterns)
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                errors.Add($"{label} cannot be empty.");
            }
            else if (pattern.IndexOfAny(['\\', '/']) >= 0)
            {
                errors.Add($"{label} '{pattern}' must match a file name, not a path.");
            }
        }
    }

    private static void ValidateRelativePattern(List<string> errors, string label, string pattern)
    {
        var segments = pattern.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            errors.Add($"{label} cannot be empty.");
            return;
        }

        foreach (var segment in segments)
        {
            if (segment == "**")
            {
                continue;
            }

            if (segment is "." or "..")
            {
                errors.Add($"{label} '{pattern}' must not contain '.' or '..' segments.");
            }
            else if (segment.IndexOfAny(['<', '>', ':', '"', '|']) >= 0)
            {
                errors.Add($"{label} '{pattern}' contains characters that are not valid in a path.");
            }
        }
    }

    private static void RequireText(List<string> errors, string label, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{label} is required.");
        }
    }
}
