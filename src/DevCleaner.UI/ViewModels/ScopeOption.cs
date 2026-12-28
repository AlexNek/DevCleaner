using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Selectable template/rule scope with its display label.</summary>
public sealed record ScopeOption(TemplateScope Value, string Label)
{
    /// <summary>All scopes in display order.</summary>
    public static IReadOnlyList<ScopeOption> All { get; } =
    [
        new(TemplateScope.DirectProjectChild, "Direct child of a project folder"),
        new(TemplateScope.DescendantsWithinProject, "Any descendant inside a project"),
    ];
}
