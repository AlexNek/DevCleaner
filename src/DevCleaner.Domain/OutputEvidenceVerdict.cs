namespace DevCleaner.Domain;

/// <summary>
/// Verdict on whether a generic-named candidate folder's contents support the "build output"
/// hypothesis. Generic names such as build, dist, out and artifacts are not trusted on their own.
/// </summary>
public enum OutputEvidenceVerdict
{
    /// <summary>No files were measured (the folder is empty or nothing was readable).</summary>
    NoFiles,

    /// <summary>Generated output without hand-authored files: a genuine output folder.</summary>
    Output,

    /// <summary>Hand-authored files without generated output: not an output folder.</summary>
    AuthoredOnly,

    /// <summary>Both generated output and hand-authored files are present.</summary>
    Mixed,

    /// <summary>Files are present but none proves generated output (archives, documents, data).</summary>
    Unclassified,
}
