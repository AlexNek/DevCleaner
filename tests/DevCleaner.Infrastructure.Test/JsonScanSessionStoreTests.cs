using System.IO;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class JsonScanSessionStoreTests
{
    [Fact]
    public void Load_returns_null_when_no_session_exists()
    {
        using var temp = new TempDirectory();
        var store = new JsonScanSessionStore(() => temp.Combine("sessions"), NullLogger.Instance);

        store.Load("p1").Should().BeNull();
        store.Load("  ").Should().BeNull();
    }

    [Fact]
    public void Save_and_Load_round_trip_findings_decisions_and_warnings()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        var store = new JsonScanSessionStore(() => directory, NullLogger.Instance);
        var session = Session("p1");

        store.Save(session);

        var path = Path.Combine(directory, "p1.json");
        File.Exists(path).Should().BeTrue();
        var json = File.ReadAllText(path);
        json.Should().Contain("\"profileId\":\"p1\"");
        json.Should().Contain("\"decision\":\"Recycle\"");
        store.Load("p1").Should().NotBeNull();
        var loaded = store.Load("p1")!;
        loaded.Should().BeEquivalentTo(session);
        var finding = loaded.Findings.Should().ContainSingle().Subject;
        finding.Decision.Should().Be(CleanupDecision.Recycle);
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.Warnings.Should().Equal("Build outputs may be regenerated.");
        loaded.Warnings.Should().Equal("Skipped unreadable folder.");
    }

    [Fact]
    public void Directory_provider_is_resolved_on_every_call()
    {
        using var temp = new TempDirectory();
        var first = temp.Combine("first");
        var second = temp.Combine("second");
        var current = first;
        var store = new JsonScanSessionStore(() => current, NullLogger.Instance);
        store.Save(Session("p1"));

        current = second;

        store.Load("p1").Should().BeNull();
        File.Exists(Path.Combine(first, "p1.json")).Should().BeTrue();
        store.Save(Session("p1"));
        File.Exists(Path.Combine(second, "p1.json")).Should().BeTrue();
    }

    [Fact]
    public void Save_sanitizes_identifier_into_safe_file_name()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        var store = new JsonScanSessionStore(() => directory, NullLogger.Instance);
        var session = Session("p:bad/name");

        store.Save(session);

        File.Exists(Path.Combine(directory, "p_bad_name.json")).Should().BeTrue();
        store.Load("p:bad/name").Should().NotBeNull();
    }

    [Fact]
    public void Delete_removes_the_session_file_and_ignores_missing_entries()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        var store = new JsonScanSessionStore(() => directory, NullLogger.Instance);
        store.Save(Session("p1"));
        store.Delete(" ");

        store.Delete("p1");
        store.Delete("p1");

        File.Exists(Path.Combine(directory, "p1.json")).Should().BeFalse();
        store.Load("p1").Should().BeNull();
    }

    [Fact]
    public void Load_returns_null_when_the_file_is_malformed()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "p1.json"), "{ broken");
        var store = new JsonScanSessionStore(() => directory, NullLogger.Instance);

        store.Load("p1").Should().BeNull();
    }

    [Fact]
    public void Save_writes_even_when_another_writer_holds_the_staging_file()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        Directory.CreateDirectory(directory);
        var store = new JsonScanSessionStore(() => directory, NullLogger.Instance);
        var sharedStaging = Path.Combine(directory, "p1.json.tmp");
        // A second writer of the same target — the save queue's consumer beside its exit flush, or another instance
        // over the same data directory — holds the staging file this write would previously have used, exclusively.
        using (new FileStream(sharedStaging, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            store.Save(Session("p1"));
        }

        store.Load("p1")!.Findings.Should().ContainSingle().Which.Decision.Should().Be(CleanupDecision.Recycle);
        File.Delete(sharedStaging);
        Directory.EnumerateFiles(directory, "*.tmp").Should().BeEmpty();
    }

    [Fact]
    public void Save_rejects_null_session_and_ignores_blank_profile_id()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        var store = new JsonScanSessionStore(() => directory, NullLogger.Instance);

        Action act = () => store.Save(null!);

        act.Should().Throw<ArgumentNullException>();
        store.Save(new ScanSession { ProfileId = "  " });
        Directory.Exists(directory).Should().BeFalse();
    }

    private static ScanSession Session(string profileId)
    {
        return new ScanSession
        {
            ProfileId = profileId,
            SavedUtc = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc),
            Findings =
            [
                new Finding
                {
                    Path = @"C:\test\root\app\bin",
                    RootPath = @"C:\test\root",
                    ProjectPath = @"C:\test\root\app",
                    TemplateId = "dotnet",
                    TemplateName = ".NET / C#",
                    IsConfirmed = true,
                    MarkerMatched = "*.csproj",
                    Warnings = ["Build outputs may be regenerated."],
                    SizeBytes = 100,
                    FileCount = 1,
                    LastWriteUtc = new DateTime(2026, 1, 10, 8, 0, 0, DateTimeKind.Utc),
                    IsFullyAnalyzed = true,
                    SuggestedDecision = CleanupDecision.Recycle,
                    Decision = CleanupDecision.Recycle,
                    Status = FindingStatus.Discovered,
                },
            ],
            RootWarnings =
            [
                new ScanSessionRootWarning
                {
                    RootPath = @"C:\",
                    Message = "Root is a drive.",
                },
            ],
            Warnings = ["Skipped unreadable folder."],
        };
    }
}
