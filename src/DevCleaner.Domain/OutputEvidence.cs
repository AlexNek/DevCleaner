namespace DevCleaner.Domain;

/// <summary>
/// Content summary collected while measuring a candidate folder: how many files look like
/// tool-generated build output and how many look hand-authored. Used to confirm folder names
/// that are too generic to trust on their own (dist, out, build, artifacts).
/// </summary>
public sealed record OutputEvidence
{
    /// <summary>No files were classified (empty folder or nothing readable).</summary>
    public static readonly OutputEvidence Empty = new();

    /// <summary>Number of files that look like tool-generated build output.</summary>
    public int GeneratedFileCount { get; init; }

    /// <summary>File name of the first generated-output file encountered, when any.</summary>
    public string? GeneratedSample { get; init; }

    /// <summary>Number of files that look hand-authored (source, project or manifest files).</summary>
    public int AuthoredFileCount { get; init; }

    /// <summary>File name of the first hand-authored file encountered, when any.</summary>
    public string? AuthoredSample { get; init; }

    /// <summary>Number of measured files that are neither generated output nor hand-authored.</summary>
    public int OtherFileCount { get; init; }

    /// <summary>File name of the first unclassified file encountered, when any.</summary>
    public string? OtherSample { get; init; }

    /// <summary>File name of a project build configuration in the project folder that declares this folder as its output directory, when any.</summary>
    public string? DeclaredByConfig { get; init; }
}
