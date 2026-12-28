using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Writes a cleanup run report to a user-selected local path as HTML (for reading) or CSV
/// (for further analysis). Escapes all content, never uploads or syncs anything, and returns
/// failures instead of throwing.
/// </summary>
public sealed class ReportExporter : IReportExporter
{
    private readonly ILogger<ReportExporter> _logger;

    public ReportExporter(ILogger<ReportExporter> logger)
    {
        _logger = logger;
    }

    public OperationResult Export(CleanupRunRecord run, ReportFormat format, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(run);
        var destination = PathText.Normalize(destinationPath);
        if (destination.Length == 0)
        {
            return OperationResult.Fail("Export destination path is empty.");
        }

        try
        {
            var directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var content = format == ReportFormat.Html ? BuildHtml(run) : BuildCsv(run);
            File.WriteAllText(destination, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return OperationResult.Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Exporting cleanup run {RunId} to {Destination} failed", run.Id, destination);
            return OperationResult.Fail($"Export failed: {ex.Message}");
        }
    }

    private static string BuildHtml(CleanupRunRecord run)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\">");
        builder.AppendLine($"<title>DevCleaner cleanup run {Encode(run.Id)}</title>");
        builder.AppendLine("<style>body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#222}"
            + "table{border-collapse:collapse;width:100%;margin-top:16px}"
            + "th,td{border:1px solid #ccc;padding:6px 8px;text-align:left;vertical-align:top}"
            + "th{background:#f3f3f3}code{font-family:Consolas,monospace}</style></head><body>");
        builder.AppendLine($"<h1>DevCleaner cleanup run</h1>");
        builder.AppendLine("<table><tbody>");
        AppendSummaryRow(builder, "Run", run.Id);
        AppendSummaryRow(builder, "Started (UTC)", run.StartedUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        AppendSummaryRow(builder, "Completed (UTC)", run.CompletedUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        AppendSummaryRow(builder, "Profile", run.ProfileName ?? "(none)");
        AppendSummaryRow(builder, "Entries", run.Entries.Count.ToString(CultureInfo.InvariantCulture));
        AppendSummaryRow(builder, "Total size", FormatSize(run.Entries.Sum(entry => entry.SizeBytes)));
        builder.AppendLine("</tbody></table>");

        builder.AppendLine("<table><thead><tr>"
            + "<th>Timestamp (UTC)</th><th>Root</th><th>Candidate</th><th>Source</th>"
            + "<th>Decision</th><th>Outcome</th><th>Size</th><th>Files</th>"
            + "<th>Reason</th><th>Archive destination</th></tr></thead><tbody>");
        foreach (var entry in run.Entries)
        {
            builder.Append("<tr>");
            builder.Append($"<td>{Encode(entry.TimestampUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))}</td>");
            builder.Append($"<td><code>{Encode(entry.RootPath)}</code></td>");
            builder.Append($"<td><code>{Encode(entry.CandidatePath)}</code></td>");
            builder.Append($"<td>{Encode(entry.SourceName)}</td>");
            builder.Append($"<td>{Encode(entry.Decision.ToString())}</td>");
            builder.Append($"<td>{Encode(entry.Outcome.ToString())}</td>");
            builder.Append($"<td>{Encode(FormatSize(entry.SizeBytes))}</td>");
            builder.Append($"<td>{entry.FileCount.ToString(CultureInfo.InvariantCulture)}</td>");
            builder.Append($"<td>{Encode(entry.FailureReason ?? string.Empty)}</td>");
            builder.Append($"<td><code>{Encode(entry.ArchiveDestination ?? string.Empty)}</code></td>");
            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table></body></html>");
        return builder.ToString();
    }

    private static string BuildCsv(CleanupRunRecord run)
    {
        var builder = new StringBuilder();
        builder.AppendLine("TimestampUtc,RootPath,CandidatePath,SourceName,Decision,Outcome,SizeBytes,FileCount,Reason,ArchiveDestination");
        foreach (var entry in run.Entries)
        {
            builder.Append(string.Join(',',
                Csv(entry.TimestampUtc.ToString("O", CultureInfo.InvariantCulture)),
                Csv(entry.RootPath),
                Csv(entry.CandidatePath),
                Csv(entry.SourceName),
                Csv(entry.Decision.ToString()),
                Csv(entry.Outcome.ToString()),
                Csv(entry.SizeBytes.ToString(CultureInfo.InvariantCulture)),
                Csv(entry.FileCount.ToString(CultureInfo.InvariantCulture)),
                Csv(entry.FailureReason ?? string.Empty),
                Csv(entry.ArchiveDestination ?? string.Empty)));
            builder.AppendLine();
        }

        return builder.ToString();
    }

    private static void AppendSummaryRow(StringBuilder builder, string label, string value)
    {
        builder.AppendLine($"<tr><th>{Encode(label)}</th><td>{Encode(value)}</td></tr>");
    }

    private static string Encode(string value)
    {
        return WebUtility.HtmlEncode(value);
    }

    private static string Csv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1L << 30)
        {
            return $"{bytes / (double)(1L << 30):F2} GB ({bytes.ToString(CultureInfo.InvariantCulture)} bytes)";
        }

        if (bytes >= 1L << 20)
        {
            return $"{bytes / (double)(1L << 20):F2} MB ({bytes.ToString(CultureInfo.InvariantCulture)} bytes)";
        }

        if (bytes >= 1L << 10)
        {
            return $"{bytes / (double)(1L << 10):F2} KB ({bytes.ToString(CultureInfo.InvariantCulture)} bytes)";
        }

        return $"{bytes.ToString(CultureInfo.InvariantCulture)} bytes";
    }
}
