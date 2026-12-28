namespace DevCleaner.Domain;

/// <summary>
/// How a measured file contributes to a folder's output-evidence summary.
/// </summary>
public enum ContentEvidenceKind
{
    /// <summary>Tool-generated build output (compiled binaries, build metadata, hashed bundles).</summary>
    Generated,

    /// <summary>Hand-authored source, project or manifest file.</summary>
    Authored,

    /// <summary>Neither: archives, documents, data and other files.</summary>
    Other,
}
