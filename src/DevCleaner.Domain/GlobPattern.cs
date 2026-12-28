namespace DevCleaner.Domain;

/// <summary>
/// Case-insensitive wildcard matching for file names and single path segments.
/// Supports '*' (zero or more characters) and '?' (one character).
/// </summary>
public static class GlobPattern
{
    /// <summary>Returns true when the value matches the wildcard pattern.</summary>
    public static bool Matches(string? pattern, string? value)
    {
        if (string.IsNullOrEmpty(pattern) || value is null)
        {
            return false;
        }

        var p = 0;
        var v = 0;
        var star = -1;
        var starValue = 0;

        while (v < value.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(value[v])))
            {
                p++;
                v++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                starValue = v;
            }
            else if (star >= 0)
            {
                p = star + 1;
                v = ++starValue;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }
}
