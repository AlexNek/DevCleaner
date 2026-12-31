using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Field mapping between the custom-rule editor's text/flag values and a <see cref="CustomRule"/>,
/// so the editor holds one definition of how its fields become a saved rule.
/// </summary>
public sealed record CustomRuleDraft(
    string Name,
    string Description,
    string DirectoryName,
    string RelativePathPattern,
    string RequiredProjectMarkersText,
    TemplateScope Scope,
    string ExcludedPathsText,
    string ExcludedNamesText,
    string Warning)
{
    /// <summary>Reads a rule's values into the editor's raw text form (null yields empty fields).</summary>
    public static CustomRuleDraft From(CustomRule? rule) => new(
        rule?.Name ?? string.Empty,
        rule?.Description ?? string.Empty,
        rule?.DirectoryName ?? string.Empty,
        rule?.RelativePathPattern ?? string.Empty,
        Join(rule?.RequiredProjectMarkers),
        rule?.Scope ?? TemplateScope.DirectProjectChild,
        Join(rule?.ExcludedPaths),
        Join(rule?.ExcludedNames),
        rule?.Warning ?? string.Empty);

    /// <summary>Builds a rule with the given id from the edited values.</summary>
    public CustomRule Apply(string id) => new()
    {
        Id = id,
        Name = Name.Trim(),
        Description = Description.Trim(),
        DirectoryName = string.IsNullOrWhiteSpace(DirectoryName) ? null : DirectoryName.Trim(),
        RelativePathPattern = string.IsNullOrWhiteSpace(RelativePathPattern) ? null : RelativePathPattern.Trim(),
        RequiredProjectMarkers = ListTextParser.SplitList(RequiredProjectMarkersText),
        Scope = Scope,
        ExcludedPaths = ListTextParser.SplitList(ExcludedPathsText),
        ExcludedNames = ListTextParser.SplitList(ExcludedNamesText),
        Warning = Warning.Trim(),
    };

    private static string Join(IReadOnlyList<string>? values) => values is null ? string.Empty : string.Join(", ", values);
}
