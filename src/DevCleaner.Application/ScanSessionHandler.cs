using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Discovery session workflow: saves the findings, warnings and pending decisions of a scan
/// per profile, restores them on the next launch and clears them when a new scan starts or
/// the profile is deleted. Stored files stay local on the machine.
/// </summary>
public sealed class ScanSessionHandler
{
    private readonly IScanSessionStore _store;
    private readonly IClock _clock;

    public ScanSessionHandler(IScanSessionStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>Loads and maps the saved session off the calling thread; null when none exists.</summary>
    public Task<RestoredScanSession?> LoadAsync(string profileId) => Task.Run(() => Load(profileId));

    /// <summary>Loads and maps the saved session for a profile, or null when none exists.</summary>
    public RestoredScanSession? Load(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return null;
        }

        var session = _store.Load(profileId);
        if (session is null)
        {
            return null;
        }

        var rootWarnings = session.RootWarnings
            .Select(warning => new RootWarning(warning.RootPath, warning.Message))
            .ToList();
        return new RestoredScanSession(
            session.SavedUtc,
            new ScanResult
            {
                Findings = session.Findings,
                RootWarnings = rootWarnings,
                Warnings = session.Warnings,
                Elapsed = session.Elapsed,
            },
            session.CleanupPausedForLater ?? WasInterruptedMidRun(session.Findings));
    }

    /// <summary>
    /// Infers a paused-for-later run for sessions saved before pause tracking: findings already
    /// processed are mixed with findings still discovered and marked for action.
    /// </summary>
    private static bool WasInterruptedMidRun(IReadOnlyList<Finding> findings)
    {
        var hasProcessed = findings.Any(finding => finding.Status is FindingStatus.Recycled
            or FindingStatus.Archived
            or FindingStatus.Removed);
        var hasRemaining = findings.Any(finding => DecisionPolicy.IsActDecision(finding.Decision)
            && finding.Status == FindingStatus.Discovered);
        return hasProcessed && hasRemaining;
    }

    /// <summary>Saves the session for the profile; an empty finding list removes any saved session.</summary>
    public void Save(
        string profileId,
        IReadOnlyList<Finding> findings,
        IReadOnlyList<RootWarning> rootWarnings,
        IReadOnlyList<string> warnings,
        TimeSpan elapsed,
        bool cleanupPausedForLater = false)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(rootWarnings);
        ArgumentNullException.ThrowIfNull(warnings);
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return;
        }

        if (findings.Count == 0)
        {
            _store.Delete(profileId);
            return;
        }

        _store.Save(new ScanSession
        {
            ProfileId = profileId,
            SavedUtc = _clock.UtcNow,
            Elapsed = elapsed,
            Findings = findings.ToList(),
            RootWarnings = rootWarnings
                .Select(warning => new ScanSessionRootWarning
                {
                    RootPath = warning.RootPath,
                    Message = warning.Message,
                })
                .ToList(),
            Warnings = warnings.ToList(),
            CleanupPausedForLater = cleanupPausedForLater,
        });
    }

    /// <summary>
    /// Saves the session for the profile off the calling thread; an empty finding list removes any saved session.
    /// </summary>
    public Task SaveAsync(
        string profileId,
        IReadOnlyList<Finding> findings,
        IReadOnlyList<RootWarning> rootWarnings,
        IReadOnlyList<string> warnings,
        TimeSpan elapsed,
        bool cleanupPausedForLater = false)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(rootWarnings);
        ArgumentNullException.ThrowIfNull(warnings);
        return Task.Run(() => Save(profileId, findings, rootWarnings, warnings, elapsed, cleanupPausedForLater));
    }

    /// <summary>Deletes the saved session for the profile off the calling thread.</summary>
    public Task DeleteAsync(string profileId) => Task.Run(() => Delete(profileId));

    /// <summary>Deletes the saved session for the profile.</summary>
    private void Delete(string profileId)
    {
        if (!string.IsNullOrWhiteSpace(profileId))
        {
            _store.Delete(profileId);
        }
    }
}
