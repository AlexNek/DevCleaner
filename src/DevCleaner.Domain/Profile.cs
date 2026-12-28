namespace DevCleaner.Domain;

/// <summary>
/// A profile groups roots (with their templates), custom rules, exclusions and the archive
/// destination for repeated use.
/// </summary>
public sealed record Profile
{
    /// <summary>Stable identifier; also the file name stem of the profile file.</summary>
    public required string Id { get; init; }

    /// <summary>Display name.</summary>
    public required string Name { get; init; }

    /// <summary>Configured roots and their enabled templates.</summary>
    public IReadOnlyList<RootConfiguration> Roots { get; init; } = [];

    /// <summary>Identifiers of custom rules enabled for this profile.</summary>
    public IReadOnlyList<string> CustomRuleIds { get; init; } = [];

    /// <summary>Exact paths and documented relative-path patterns excluded from scans.</summary>
    public IReadOnlyList<string> Exclusions { get; init; } = [];

    /// <summary>Per-profile archive directory; overrides the default in settings when set.</summary>
    public string? ArchiveDirectory { get; init; }

    /// <summary>Age threshold in days used to mark findings stale; null uses the settings default.</summary>
    public int? AgeThresholdDays { get; init; }

    /// <summary>Opt-in permanent deletion; false for a new profile.</summary>
    public bool AllowPermanentDeletion { get; init; }

    /// <summary>Protected-content screening level; Balanced (default) treats package project/solution files in confirmed dependency stores as package content, Paranoid keeps them protected everywhere.</summary>
    public ProtectionLevel ProtectionLevel { get; init; }
}
