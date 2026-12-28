namespace DevCleaner.Domain;

/// <summary>
/// Writes a cleanup run report to a user-selected local path as HTML or CSV.
/// </summary>
public interface IReportExporter
{
    /// <summary>Exports the run report; I/O failures are returned, never thrown.</summary>
    OperationResult Export(CleanupRunRecord run, ReportFormat format, string destinationPath);
}
