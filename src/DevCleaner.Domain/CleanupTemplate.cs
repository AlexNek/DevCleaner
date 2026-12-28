namespace DevCleaner.Domain;

/// <summary>
/// Rule data for a built-in or user-created cleanup template. Templates identify likely
/// artifacts; they cannot guarantee that users have never stored valuable files there.
/// </summary>
public sealed record CleanupTemplate
{
    /// <summary>Stable identifier; also the file name stem of a user template.</summary>
    public required string Id { get; init; }

    /// <summary>Display name, for example ".NET / C#".</summary>
    public required string Name { get; init; }

    /// <summary>What the template recognizes and cautions.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Candidate directory names, for example "bin" or "node_modules".</summary>
    public IReadOnlyList<string> CandidateDirectoryNames { get; init; } = [];

    /// <summary>Marker file patterns (for example "*.csproj", "package.json") that confirm a match.</summary>
    public IReadOnlyList<string> MarkerPatterns { get; init; } = [];

    /// <summary>Relative position of the candidate to the project marker.</summary>
    public TemplateScope Scope { get; init; } = TemplateScope.DirectProjectChild;

    /// <summary>Directory names that cancel a match.</summary>
    public IReadOnlyList<string> ExcludedNames { get; init; } = [];

    /// <summary>
    /// Rule-level caution shown once when a matched finding is investigated. Never copied
    /// onto finding warnings; routine regeneration belongs in <see cref="Consequence"/>.
    /// </summary>
    public string Warning { get; init; } = string.Empty;

    /// <summary>Consequence of removing the folder (regeneration cost, network access).</summary>
    public string Consequence { get; init; } = string.Empty;

    /// <summary>Suggested decision for a confirmed, non-stale finding.</summary>
    public CleanupDecision SuggestedDecision { get; init; } = CleanupDecision.Recycle;

    /// <summary>True when the candidate's contents are regenerable build outputs (stale → still Recycle).</summary>
    public bool IsBuildArtifact { get; init; } = true;

    /// <summary>
    /// True for dependency stores (for example node_modules) whose own package source files are
    /// expected; protected-content checks inside them cover version-control metadata and
    /// project/solution files only, never package source files.
    /// </summary>
    public bool IsDependencyFolder { get; init; }

    /// <summary>
    /// True when every file inside the candidate is tool-generated, including files using
    /// project/solution or source extensions (for example a .NET obj folder). Protected-content
    /// checks on confirmed matches then cover version-control metadata only; reparse points
    /// remain blocked.
    /// </summary>
    public bool IsGeneratedOutput { get; init; }

    /// <summary>
    /// True for generic-name templates (dist, out, build, artifacts) whose folder name is not
    /// trusted on its own: a confirmed match is a finding only when the folder's contents show
    /// build-output evidence, a folder holding only hand-authored files is not reported, and a
    /// folder with mixed or unclassified contents is kept with a warning and suggested for Keep.
    /// </summary>
    public bool RequiresOutputEvidence { get; init; }

    /// <summary>True for templates shipped read-only inside the application package.</summary>
    public bool IsBuiltIn { get; init; }

    /// <summary>
    /// True for built-in templates that are applied to every root automatically; marker
    /// matching decides which folders they actually report. User templates stay opt-in.
    /// </summary>
    public bool IsAutoDetected => IsBuiltIn;
}
