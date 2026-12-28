namespace DevCleaner.Domain;

/// <summary>
/// How strictly a candidate is screened for protected content, chosen per profile.
/// Version-control metadata and reparse points always block regardless of this level.
/// </summary>
public enum ProtectionLevel
{
    /// <summary>
    /// Default. Inside a confirmed dependency store (for example node_modules beside
    /// package.json), package-shipped project and solution files are expected package content
    /// and never block the finding. Outside dependency stores protection is unchanged.
    /// </summary>
    Balanced,

    /// <summary>
    /// Project and solution files are protected wherever they appear, including
    /// inside dependency stores, so a third-party package shipping a sample solution blocks
    /// the whole finding.
    /// </summary>
    Paranoid,
}
