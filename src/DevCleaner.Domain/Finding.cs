namespace DevCleaner.Domain;

/// <summary>
/// A candidate folder discovered by a scan together with its match evidence, measurements,
/// decision and current status.
/// </summary>
public sealed record Finding
{
    /// <summary>Normalized full path of the candidate folder; also the finding identity.</summary>
    public required string Path { get; init; }

    /// <summary>Normalized path of the root that produced this finding.</summary>
    public required string RootPath { get; init; }

    /// <summary>Associated project folder (marker-containing directory) when confirmed.</summary>
    public string? ProjectPath { get; init; }

    /// <summary>Template identifier that matched; for a custom rule this is the rule identifier.</summary>
    public required string TemplateId { get; init; }

    /// <summary>Display name of the matching template or rule.</summary>
    public required string TemplateName { get; init; }

    /// <summary>Custom rule identifier when matched by a custom rule; null for templates.</summary>
    public string? CustomRuleId { get; init; }

    /// <summary>True when a required project marker confirmed the match.</summary>
    public bool IsConfirmed { get; init; }

    /// <summary>The marker file pattern that confirmed the match, when any.</summary>
    public string? MarkerMatched { get; init; }

    /// <summary>
    /// Evidence-based cautions about this specific finding (unconfirmed match, incomplete size,
    /// blocked content); remain visible in bulk decisions. Never filled from template or rule text.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Measured size in bytes; null until size estimation completes or when unavailable.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>Measured file count; null until size estimation completes or when unavailable.</summary>
    public int? FileCount { get; init; }

    /// <summary>Newest last-write time found inside the candidate; null when unavailable.</summary>
    public DateTime? LastWriteUtc { get; init; }

    /// <summary>True when size estimation could not read every file (the size is a lower bound).</summary>
    public bool SizeIsIncomplete { get; init; }

    /// <summary>Nearest enclosing candidate path when this finding is nested inside another candidate.</summary>
    public string? ParentCandidatePath { get; init; }

    /// <summary>True when nested inside another candidate; nested sizes are not double-counted.</summary>
    public bool IsNested => ParentCandidatePath is not null;

    /// <summary>True when protected content was found inside the candidate; blocks the finding.</summary>
    public bool ContainsProtectedContent { get; init; }

    /// <summary>Description of the protected content that blocked the finding.</summary>
    public string? ProtectedContentDetail { get; init; }

    /// <summary>True when a reparse point was found inside the candidate; blocks the finding.</summary>
    public bool ContainsReparsePoint { get; init; }

    /// <summary>Description of the embedded reparse point.</summary>
    public string? ReparsePointDetail { get; init; }

    /// <summary>
    /// True when the matching template is a dependency folder whose package source files are
    /// expected; protected-content checks then skip source-file extensions.
    /// </summary>
    public bool IsDependencyFolder { get; init; }

    /// <summary>
    /// True when the matching template declares that the candidate holds tool-generated output
    /// (such as a .NET bin/obj folder); on confirmed findings project/solution and source files
    /// inside are not treated as protected content.
    /// </summary>
    public bool IsGeneratedOutput { get; init; }

    /// <summary>
    /// Content-evidence summary measured for the candidate (generated output versus
    /// hand-authored files); used to confirm generic-name matches and shown when investigating.
    /// Null until size estimation completes.
    /// </summary>
    public OutputEvidence? OutputEvidence { get; init; }

    /// <summary>True once discovery and size estimation have finished for this finding.</summary>
    public bool IsFullyAnalyzed { get; init; }

    /// <summary>Suggestion computed at discovery; never applied automatically.</summary>
    public CleanupDecision SuggestedDecision { get; init; }

    /// <summary>Explicit user decision; Keep until the user decides otherwise.</summary>
    public CleanupDecision Decision { get; init; }

    /// <summary>Current lifecycle status.</summary>
    public FindingStatus Status { get; init; }

    /// <summary>Actionable failure or skip reason set during cleanup.</summary>
    public string? FailureReason { get; init; }

    /// <summary>True when protected content or an embedded reparse point blocks the finding.</summary>
    public bool IsProtected => ContainsProtectedContent || ContainsReparsePoint;

    /// <summary>True when the finding cannot be acted on (blocked or inaccessible).</summary>
    public bool IsBlocked => Status is FindingStatus.Blocked or FindingStatus.Inaccessible;

    /// <summary>True when "Mark all eligible" may mark this finding with its suggested decision.</summary>
    public bool IsEligibleForBulkSelection =>
        IsFullyAnalyzed
        && IsConfirmed
        && !IsBlocked
        && Status == FindingStatus.Discovered
        && SuggestedDecision is CleanupDecision.Recycle or CleanupDecision.Archive;
}
