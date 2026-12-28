namespace DevCleaner.Domain;

/// <summary>
/// Where a candidate folder must sit relative to a project marker to be confirmed.
/// </summary>
public enum TemplateScope
{
    /// <summary>The candidate is a direct child of a folder that contains a project marker file.</summary>
    DirectProjectChild,

    /// <summary>The candidate is any descendant of a folder that contains a project marker file.</summary>
    DescendantsWithinProject,
}
