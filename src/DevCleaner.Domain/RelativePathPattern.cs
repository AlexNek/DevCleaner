namespace DevCleaner.Domain;

/// <summary>
/// Documented relative-path pattern matcher for exclusions and custom rules.
/// Segments are separated by '/' or '\'; '*' and '?' match within one segment; '**' matches
/// zero or more segments. Matching is case-insensitive.
/// </summary>
public static class RelativePathPattern
{
    /// <summary>Returns true when the relative path matches the pattern.</summary>
    public static bool Matches(string? pattern, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return false;
        }

        var patternSegments = Split(pattern);
        var pathSegments = Split(relativePath ?? string.Empty);
        var dp = new bool[patternSegments.Length + 1, pathSegments.Length + 1];
        dp[0, 0] = true;

        for (var i = 1; i <= patternSegments.Length; i++)
        {
            if (patternSegments[i - 1] == "**")
            {
                dp[i, 0] = dp[i - 1, 0];
                for (var j = 1; j <= pathSegments.Length; j++)
                {
                    dp[i, j] = dp[i - 1, j] || dp[i, j - 1];
                }
            }
            else
            {
                for (var j = 1; j <= pathSegments.Length; j++)
                {
                    dp[i, j] = dp[i - 1, j - 1] && GlobPattern.Matches(patternSegments[i - 1], pathSegments[j - 1]);
                }
            }
        }

        return dp[patternSegments.Length, pathSegments.Length];
    }

    private static string[] Split(string text)
    {
        return text.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
    }
}
