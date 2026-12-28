namespace DevCleaner.Domain;

/// <summary>
/// Root hygiene helpers: configured roots are kept non-overlapping so a nested root is not
/// scanned twice. Pure string logic; Domain never touches System.IO.
/// </summary>
public static class RootPathPolicy
{
    /// <summary>Result of collapsing nested roots: kept roots and the dropped nested paths.</summary>
    public sealed record CollapsedRoots(IReadOnlyList<RootConfiguration> Roots, IReadOnlyList<string> DroppedPaths);

    /// <summary>
    /// Keeps only roots that do not sit strictly inside another configured root. When two roots
    /// are nested the broader one wins regardless of order; the order of kept roots is preserved.
    /// Empty or relative paths are kept untouched so their own validation can report them.
    /// </summary>
    public static CollapsedRoots CollapseNested(IReadOnlyList<RootConfiguration> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var normalized = roots
            .Select(root => (Root: root, Path: PathText.Normalize(root.Path)))
            .ToList();
        var kept = new List<RootConfiguration>(normalized.Count);
        var dropped = new List<string>();
        for (var i = 0; i < normalized.Count; i++)
        {
            var (root, path) = normalized[i];
            if (path.Length == 0 || !PathText.IsAbsolute(path))
            {
                kept.Add(root);
                continue;
            }

            var enclosed = false;
            for (var j = 0; j < normalized.Count; j++)
            {
                if (j == i)
                {
                    continue;
                }

                var otherPath = normalized[j].Path;
                if (otherPath.Length > 0
                    && PathText.IsAbsolute(otherPath)
                    && PathText.IsWithin(otherPath, path))
                {
                    enclosed = true;
                    break;
                }
            }

            if (enclosed)
            {
                dropped.Add(path);
                continue;
            }

            kept.Add(root);
        }

        return new CollapsedRoots(kept, dropped);
    }

    /// <summary>
    /// Returns the configured root path that strictly contains the candidate path, or null when
    /// no configured root contains it.
    /// </summary>
    public static string? FindContainingPath(IEnumerable<string> rootPaths, string? candidatePath)
    {
        ArgumentNullException.ThrowIfNull(rootPaths);
        var normalizedCandidate = PathText.Normalize(candidatePath);
        if (normalizedCandidate.Length == 0)
        {
            return null;
        }

        foreach (var rootPath in rootPaths)
        {
            var normalizedRoot = PathText.Normalize(rootPath);
            if (normalizedRoot.Length > 0 && PathText.IsWithin(normalizedRoot, normalizedCandidate))
            {
                return normalizedRoot;
            }
        }

        return null;
    }
}
