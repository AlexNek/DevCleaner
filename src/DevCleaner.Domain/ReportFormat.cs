namespace DevCleaner.Domain;

/// <summary>
/// Report export format written to a user-selected path.
/// </summary>
public enum ReportFormat
{
    /// <summary>Static HTML document for reading.</summary>
    Html,

    /// <summary>Comma-separated values for further analysis.</summary>
    Csv,
}
