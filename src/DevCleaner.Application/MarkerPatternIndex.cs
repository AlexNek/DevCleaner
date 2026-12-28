using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Name-indexed lookup for marker patterns: patterns without wildcards resolve with one
/// dictionary lookup and only wildcard patterns are tested against the file name.
/// Matches <see cref="GlobPattern.Matches"/> semantics.
/// </summary>
internal sealed class MarkerPatternIndex
{
    private static readonly char[] WildcardChars = ['*', '?'];

    private readonly Dictionary<string, string> _exact = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _wildcards = [];

    public MarkerPatternIndex(IEnumerable<string> patterns)
    {
        foreach (var pattern in patterns)
        {
            if (string.IsNullOrEmpty(pattern))
            {
                continue;
            }

            if (pattern.IndexOfAny(WildcardChars) < 0)
            {
                _exact.TryAdd(pattern, pattern);
            }
            else
            {
                _wildcards.Add(pattern);
            }
        }
    }

    /// <summary>True when no pattern was supplied.</summary>
    public bool IsEmpty => _exact.Count == 0 && _wildcards.Count == 0;

    /// <summary>True when any pattern matches the file name.</summary>
    public bool MatchesAny(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return false;
        }

        return _exact.ContainsKey(fileName) || _wildcards.Any(pattern => GlobPattern.Matches(pattern, fileName));
    }

    /// <summary>Records every pattern that matches the file name in the target map with the directory path.</summary>
    public void CollectMatches(string fileName, string directoryPath, IDictionary<string, string> target)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        if (_exact.TryGetValue(fileName, out var exactPattern))
        {
            target[exactPattern] = directoryPath;
        }

        foreach (var pattern in _wildcards)
        {
            if (GlobPattern.Matches(pattern, fileName))
            {
                target[pattern] = directoryPath;
            }
        }
    }
}
