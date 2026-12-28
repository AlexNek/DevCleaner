namespace DevCleaner.Domain;

/// <summary>
/// User-created directory cleanup rule: an exact directory name or a relative-path pattern,
/// optional project markers, matching scope, exclusions and a warning.
/// </summary>
public sealed record CustomRule
{
    /// <summary>Stable identifier; also the file name stem of the rule file.</summary>
    public required string Id { get; init; }

    /// <summary>Display name.</summary>
    public required string Name { get; init; }

    /// <summary>What the rule matches and why.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Exact directory name, or null when <see cref="RelativePathPattern"/> is used.</summary>
    public string? DirectoryName { get; init; }

    /// <summary>
    /// Relative-path pattern matched against the candidate path relative to the root
    /// (segments separated by '/', '*' and '?' within a segment, '**' for zero or more segments).
    /// </summary>
    public string? RelativePathPattern { get; init; }

    /// <summary>Marker file patterns that confirm a match; empty means the rule is self-confirming.</summary>
    public IReadOnlyList<string> RequiredProjectMarkers { get; init; } = [];

    /// <summary>Where the candidate sits relative to a required project marker.</summary>
    public TemplateScope Scope { get; init; } = TemplateScope.DirectProjectChild;

    /// <summary>Exact or relative-path patterns excluded from this rule.</summary>
    public IReadOnlyList<string> ExcludedPaths { get; init; } = [];

    /// <summary>Directory names excluded from this rule.</summary>
    public IReadOnlyList<string> ExcludedNames { get; init; } = [];

    /// <summary>
    /// Rule-level caution describing regeneration cost or possible data loss, shown once
    /// when a matched finding is investigated. Never copied onto finding warnings.
    /// </summary>
    public string Warning { get; init; } = string.Empty;
}
