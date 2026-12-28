namespace DevCleaner.Domain;

/// <summary>
/// Application settings as a plain DTO. All file I/O lives in a store behind an interface.
/// </summary>
public sealed record UserSettings
{
    /// <summary>Default age threshold in days used to mark findings stale (0 disables staleness).</summary>
    public int AgeThresholdDays { get; init; } = 1095;

    /// <summary>Default archive directory used when the active profile sets none.</summary>
    public string? DefaultArchiveDirectory { get; init; }

    /// <summary>Number of most recent cleanup runs kept in history.</summary>
    public int HistoryRetentionRuns { get; init; } = 200;

    /// <summary>Directory where discovery session files are stored; null uses the default under the local application data folder.</summary>
    public string? DiscoverySessionDirectory { get; init; }

    /// <summary>Identifier of the last used profile.</summary>
    public string? ActiveProfileId { get; init; }

    /// <summary>Identifiers of built-in templates skipped by scans; empty means all are visible.</summary>
    public IReadOnlyList<string> HiddenBuiltInTemplateIds { get; init; } = [];

    /// <summary>Whether the Findings tab opens with the chart overview instead of the folder tree and findings table.</summary>
    public bool ShowFindingsCharts { get; init; } = true;
}
