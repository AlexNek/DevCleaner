using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Revalidates one candidate immediately before an action: root containment, exclusions, existence,
/// the protected-content and reparse walk, and drift since the scan. Returns the skip reason and the
/// fresh measure, never mutating the finding.
/// </summary>
internal sealed class CleanupItemRevalidator
{
    private readonly IFileSystemEnumerator _fileSystem;

    public CleanupItemRevalidator(IFileSystemEnumerator fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>
    /// Returns null when the candidate may be acted on, otherwise the exact reason it is skipped.
    /// <paramref name="measure"/> carries the re-read state whenever the folder could be opened.
    /// </summary>
    internal string? Revalidate(
        Finding finding,
        Profile profile,
        string? archiveDirectory,
        CancellationToken cancellationToken,
        out DirectoryMeasure? measure)
    {
        measure = null;
        var reason = DescribePreReadSkip(finding, profile, archiveDirectory);
        if (reason is not null)
        {
            return reason;
        }

        var current = _fileSystem.VerifyDirectory(
            finding.Path,
            ProtectedContentPolicy.CheckFor(finding, profile.ProtectionLevel),
            cancellationToken);
        measure = current;
        return DescribeRevalidatedSkip(finding, current) ?? DescribeDecisionSkip(finding, profile);
    }

    private string? DescribePreReadSkip(Finding finding, Profile profile, string? archiveDirectory)
    {
        var unsafeReason = RootGuard.GetUnsafeTargetReason(finding.Path, finding.RootPath);
        if (unsafeReason is not null)
        {
            return unsafeReason;
        }

        if (ExclusionMatcher.IsExcluded(finding.Path, finding.RootPath, profile.Exclusions, archiveDirectory))
        {
            return "Candidate is excluded and was skipped.";
        }

        if (!_fileSystem.DirectoryExists(finding.Path))
        {
            return "Candidate no longer exists; skipped.";
        }

        return null;
    }

    private static string? DescribeRevalidatedSkip(Finding finding, DirectoryMeasure current)
    {
        if (!current.IsAccessible)
        {
            return $"Candidate could not be re-read: {current.ErrorReason ?? "access denied"}; skipped.";
        }

        if (current.ContainsProtectedContent)
        {
            return $"Blocked: protected content found during revalidation ({current.ProtectedContentDetail}); skipped.";
        }

        if (current.ContainsReparsePoint)
        {
            return $"Blocked: reparse point found during revalidation ({current.ReparsePointDetail}); skipped.";
        }

        if (current.IsIncomplete
            || finding.SizeBytes != current.SizeBytes
            || finding.FileCount != current.FileCount
            || finding.LastWriteUtc != current.LastWriteUtc)
        {
            return "Candidate changed since scanning; skipped.";
        }

        return null;
    }

    private static string? DescribeDecisionSkip(Finding finding, Profile profile)
    {
        var validation = DecisionPolicy.Validate(finding, finding.Decision, profile.AllowPermanentDeletion);
        return validation.IsAllowed ? null : validation.Reason;
    }
}
