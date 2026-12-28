namespace DevCleaner.Domain;

/// <summary>
/// A saved root folder together with the templates explicitly enabled for it.
/// </summary>
public sealed record RootConfiguration
{
    /// <summary>Absolute root folder path.</summary>
    public required string Path { get; init; }

    /// <summary>Identifiers of the built-in or user templates enabled for this root.</summary>
    public IReadOnlyList<string> EnabledTemplateIds { get; init; } = [];
}
