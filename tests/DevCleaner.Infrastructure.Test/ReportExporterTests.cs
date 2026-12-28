using System.IO;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class ReportExporterTests
{
    private static readonly DateTime Stamp = new(2025, 6, 1, 12, 34, 56, DateTimeKind.Utc);

    [Fact]
    public void Export_html_writes_bom_escaped_content_and_size_summary()
    {
        using var temp = new TempDirectory();
        var exporter = new ReportExporter(NullLogger<ReportExporter>.Instance);
        var destination = temp.Combine("nested", "report.html");
        var run = new CleanupRunRecord
        {
            Id = "run-1",
            StartedUtc = Stamp,
            CompletedUtc = Stamp.AddMinutes(1),
            ProfileName = "Dev <profile>",
            Entries =
            [
                Entry(@"C:\test\root\<script>", "Source & <name>", CleanupDecision.Recycle, ActionOutcome.Recycled, 1024, 1),
                Entry(@"D:\archive\root\dist", ".NET / C#", CleanupDecision.Archive, ActionOutcome.Moved, 3072, 2) with
                {
                    FailureReason = "Reason \"quotes\"",
                    ArchiveDestination = @"D:\archive\root\dist",
                },
            ],
        };

        var result = exporter.Export(run, ReportFormat.Html, destination);

        result.Should().Be(OperationResult.Ok());
        var bytes = File.ReadAllBytes(destination);
        bytes[..3].Should().Equal((byte)0xEF, (byte)0xBB, (byte)0xBF);
        var html = File.ReadAllText(destination);
        html.Should().StartWith("<!DOCTYPE html>");
        html.Should().Contain("<title>DevCleaner cleanup run run-1</title>");
        html.Should().Contain("Dev &lt;profile&gt;");
        html.Should().Contain("C:\\test\\root\\&lt;script&gt;");
        html.Should().NotContain("<script>");
        html.Should().Contain("Source &amp; &lt;name&gt;");
        html.Should().Contain("1.00 KB (1024 bytes)");
        html.Should().Contain("3.00 KB (3072 bytes)");
        html.Should().Contain("4.00 KB (4096 bytes)");
        html.Should().Contain("Reason &quot;quotes&quot;");
        html.Should().Contain("2025-06-01 12:34:56");
        html.Should().Contain("Recycled");
        html.Should().Contain("Moved");
    }

    [Fact]
    public void Export_html_formats_missing_profile_raw_bytes_and_large_sizes()
    {
        using var temp = new TempDirectory();
        var exporter = new ReportExporter(NullLogger<ReportExporter>.Instance);
        var smallDestination = temp.Combine("small.html");
        var largeDestination = temp.Combine("large.html");
        var smallRun = new CleanupRunRecord
        {
            Id = "run-small",
            StartedUtc = Stamp,
            CompletedUtc = Stamp,
            ProfileName = null,
            Entries = [Entry(@"C:\test\root\a", "Source", CleanupDecision.Recycle, ActionOutcome.Recycled, 512, 1)],
        };
        var largeRun = new CleanupRunRecord
        {
            Id = "run-large",
            StartedUtc = Stamp,
            CompletedUtc = Stamp,
            ProfileName = "Profile",
            Entries =
            [
                Entry(@"C:\test\root\a", "Source", CleanupDecision.Recycle, ActionOutcome.Recycled, 1L << 20, 1),
                Entry(@"C:\test\root\b", "Source", CleanupDecision.Recycle, ActionOutcome.Recycled, 1L << 30, 1),
            ],
        };

        exporter.Export(smallRun, ReportFormat.Html, smallDestination).Success.Should().BeTrue();
        exporter.Export(largeRun, ReportFormat.Html, largeDestination).Success.Should().BeTrue();

        File.ReadAllText(smallDestination).Should().Contain("(none)");
        File.ReadAllText(smallDestination).Should().Contain(">512 bytes<");
        var largeHtml = File.ReadAllText(largeDestination);
        largeHtml.Should().Contain("1.00 MB (1048576 bytes)");
        largeHtml.Should().Contain("1.00 GB (1073741824 bytes)");
    }

    [Fact]
    public void Export_csv_writes_header_and_quotes_required_fields()
    {
        using var temp = new TempDirectory();
        var exporter = new ReportExporter(NullLogger<ReportExporter>.Instance);
        var destination = temp.Combine("report.csv");
        var run = new CleanupRunRecord
        {
            Id = "run-1",
            StartedUtc = Stamp,
            CompletedUtc = Stamp,
            ProfileName = "Profile",
            Entries =
            [
                Entry(@"C:\test\root\bin", ".NET / C#", CleanupDecision.Recycle, ActionOutcome.Recycled, 1024, 3),
                Entry(@"C:\test\root\dist", "My Source", CleanupDecision.Archive, ActionOutcome.Moved, 2048, 2) with
                {
                    FailureReason = "reason, with \"quotes\"",
                    ArchiveDestination = @"D:\archive\root,1\dist",
                },
            ],
        };

        var result = exporter.Export(run, ReportFormat.Csv, destination);

        result.Should().Be(OperationResult.Ok());
        var bytes = File.ReadAllBytes(destination);
        bytes[..3].Should().Equal((byte)0xEF, (byte)0xBB, (byte)0xBF);
        var lines = File.ReadAllLines(destination);
        lines.Should().Equal(
            "TimestampUtc,RootPath,CandidatePath,SourceName,Decision,Outcome,SizeBytes,FileCount,Reason,ArchiveDestination",
            "2025-06-01T12:34:56.0000000Z,C:\\test\\root,C:\\test\\root\\bin,.NET / C#,Recycle,Recycled,1024,3,,",
            "2025-06-01T12:34:56.0000000Z,C:\\test\\root,C:\\test\\root\\dist,My Source,Archive,Moved,2048,2,\"reason, with \"\"quotes\"\"\",\"D:\\archive\\root,1\\dist\"");
    }

    [Fact]
    public void Export_fails_when_destination_is_empty()
    {
        using var temp = new TempDirectory();
        var exporter = new ReportExporter(NullLogger<ReportExporter>.Instance);
        var run = new CleanupRunRecord { Id = "run-1", StartedUtc = Stamp, CompletedUtc = Stamp };

        exporter.Export(run, ReportFormat.Html, " ").Should().Be(OperationResult.Fail("Export destination path is empty."));
        exporter.Export(run, ReportFormat.Csv, string.Empty).Should().Be(OperationResult.Fail("Export destination path is empty."));
    }

    [Fact]
    public void Export_returns_failure_instead_of_throwing_when_destination_is_a_directory()
    {
        using var temp = new TempDirectory();
        var exporter = new ReportExporter(NullLogger<ReportExporter>.Instance);
        var run = new CleanupRunRecord { Id = "run-1", StartedUtc = Stamp, CompletedUtc = Stamp };

        var result = exporter.Export(run, ReportFormat.Html, temp.Path);

        result.Success.Should().BeFalse();
        result.Error.Should().StartWith("Export failed: ");
    }

    [Fact]
    public void Export_rejects_null_run()
    {
        using var temp = new TempDirectory();
        var exporter = new ReportExporter(NullLogger<ReportExporter>.Instance);

        Action act = () => exporter.Export(null!, ReportFormat.Html, temp.Combine("report.html"));

        act.Should().Throw<ArgumentNullException>();
    }

    private static HistoryEntry Entry(
        string candidatePath,
        string sourceName,
        CleanupDecision decision,
        ActionOutcome outcome,
        long sizeBytes,
        int fileCount)
    {
        return new HistoryEntry
        {
            TimestampUtc = Stamp,
            RootPath = @"C:\test\root",
            CandidatePath = candidatePath,
            SourceName = sourceName,
            Decision = decision,
            Outcome = outcome,
            SizeBytes = sizeBytes,
            FileCount = fileCount,
        };
    }
}
