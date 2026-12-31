using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Field mapping between the template editor's text/flag values and a <see cref="CleanupTemplate"/>,
/// so both editors share one definition of how the editable fields become a saved template.
/// </summary>
public sealed record TemplateDraft(
    string Name,
    string Description,
    string CandidateDirectoryNamesText,
    string MarkerPatternsText,
    string ExcludedNamesText,
    string Warning,
    string Consequence,
    TemplateScope Scope,
    CleanupDecision SuggestedDecision,
    bool IsBuildArtifact,
    bool IsDependencyFolder,
    bool IsGeneratedOutput,
    bool RequiresOutputEvidence)
{
    /// <summary>Reads a template's values into the editor's raw text form (null yields the defaults).</summary>
    public static TemplateDraft From(CleanupTemplate? template) => new(
        template?.Name ?? string.Empty,
        template?.Description ?? string.Empty,
        Join(template?.CandidateDirectoryNames),
        Join(template?.MarkerPatterns),
        Join(template?.ExcludedNames),
        template?.Warning ?? string.Empty,
        template?.Consequence ?? string.Empty,
        template?.Scope ?? TemplateScope.DirectProjectChild,
        template?.SuggestedDecision ?? CleanupDecision.Recycle,
        template?.IsBuildArtifact ?? true,
        template?.IsDependencyFolder ?? false,
        template?.IsGeneratedOutput ?? false,
        template?.RequiresOutputEvidence ?? false);

    /// <summary>Applies the edited values onto an existing template, marking it a user (non-built-in) template.</summary>
    public CleanupTemplate ApplyTo(CleanupTemplate template) => template with
    {
        Name = Name.Trim(),
        Description = Description.Trim(),
        CandidateDirectoryNames = ListTextParser.SplitList(CandidateDirectoryNamesText),
        MarkerPatterns = ListTextParser.SplitList(MarkerPatternsText),
        Scope = Scope,
        ExcludedNames = ListTextParser.SplitList(ExcludedNamesText),
        Warning = Warning.Trim(),
        Consequence = Consequence.Trim(),
        SuggestedDecision = SuggestedDecision,
        IsBuildArtifact = IsBuildArtifact,
        IsDependencyFolder = IsDependencyFolder,
        IsGeneratedOutput = IsGeneratedOutput,
        RequiresOutputEvidence = RequiresOutputEvidence,
        IsBuiltIn = false,
    };

    private static string Join(IReadOnlyList<string>? values) => values is null ? string.Empty : string.Join(", ", values);
}
