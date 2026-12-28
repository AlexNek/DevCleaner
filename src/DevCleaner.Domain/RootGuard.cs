namespace DevCleaner.Domain;

/// <summary>
/// Root protection and containment checks applied before any delete or move.
/// </summary>
public static class RootGuard
{
    /// <summary>
    /// A configured root is safe to scan when it is absolute and is not a filesystem root.
    /// A filesystem root may still be scanned (with a broad-root warning) but is never a
    /// deletion target.
    /// </summary>
    public static bool IsSafeConfiguredRoot(string? rootPath)
    {
        var normalized = PathText.Normalize(rootPath);
        return normalized.Length > 0 && PathText.IsAbsolute(normalized) && !PathText.IsFilesystemRoot(normalized);
    }

    /// <summary>
    /// True when the candidate may be acted on for the given root: it is strictly inside the
    /// root, is not the root itself, is not a filesystem root, and lies on an absolute path.
    /// </summary>
    public static bool IsSafeCleanupTarget(string? candidatePath, string? rootPath)
    {
        return GetUnsafeTargetReason(candidatePath, rootPath) is null;
    }

    /// <summary>
    /// Explains why a candidate may not be acted on for the given root; null when it is safe.
    /// </summary>
    public static string? GetUnsafeTargetReason(string? candidatePath, string? rootPath)
    {
        var candidate = PathText.Normalize(candidatePath);
        var root = PathText.Normalize(rootPath);
        if (candidate.Length == 0 || !PathText.IsAbsolute(candidate))
        {
            return "Candidate path is not an absolute path.";
        }

        if (PathText.IsFilesystemRoot(candidate))
        {
            return "Refusing to act on a filesystem root.";
        }

        if (root.Length == 0 || !PathText.IsAbsolute(root))
        {
            return "Configured root is not an absolute path.";
        }

        if (PathText.IsFilesystemRoot(root))
        {
            return "Refusing to act on a filesystem root.";
        }

        if (PathText.EqualsPath(candidate, root))
        {
            return "Refusing to act on a configured root itself.";
        }

        if (!PathText.IsWithin(root, candidate))
        {
            return $"Candidate is outside the configured root '{root}'.";
        }

        return null;
    }
}
