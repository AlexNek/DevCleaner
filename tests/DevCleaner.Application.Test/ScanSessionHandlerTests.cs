using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class ScanSessionHandlerTests
{
    [Fact]
    public async Task Save_stamps_time_maps_warnings_and_Load_round_trips_them()
    {
        var store = new InMemoryScanSessionStore();
        var clock = new FakeClock();
        var handler = new ScanSessionHandler(store, clock);
        var finding = Finding(@"C:\test\root\app\bin", CleanupDecision.Recycle);
        var rootWarnings = new[] { new RootWarning(@"C:\", "Root is a drive.") };
        var warnings = new[] { "Skipped unreadable folder." };

        await handler.SaveAsync("p1", [finding], rootWarnings, warnings, TimeSpan.FromSeconds(12.5), cleanupPausedForLater: true);

        store.Load("p1").Should().NotBeNull();
        var saved = store.Load("p1")!;
        saved.ProfileId.Should().Be("p1");
        saved.SavedUtc.Should().Be(clock.UtcNow);
        saved.Elapsed.Should().Be(TimeSpan.FromSeconds(12.5));
        saved.CleanupPausedForLater.Should().BeTrue();
        saved.Findings.Should().ContainSingle().Which.Should().BeEquivalentTo(finding);
        saved.RootWarnings.Should().ContainSingle();
        saved.RootWarnings[0].RootPath.Should().Be(@"C:\");
        saved.RootWarnings[0].Message.Should().Be("Root is a drive.");
        saved.Warnings.Should().Equal("Skipped unreadable folder.");

        (await handler.LoadAsync("p1")).Should().NotBeNull();
        var restored = (await handler.LoadAsync("p1"))!;
        restored.SavedUtc.Should().Be(clock.UtcNow);
        restored.CleanupPausedForLater.Should().BeTrue();
        restored.Result.Findings.Should().ContainSingle().Which.Should().BeEquivalentTo(finding);
        restored.Result.Findings[0].Decision.Should().Be(CleanupDecision.Recycle);
        var warning = restored.Result.RootWarnings.Should().ContainSingle().Subject;
        warning.RootPath.Should().Be(@"C:\");
        warning.Message.Should().Be("Root is a drive.");
        restored.Result.Warnings.Should().Equal("Skipped unreadable folder.");
        restored.Result.WasCancelled.Should().BeFalse();
        restored.Result.Elapsed.Should().Be(TimeSpan.FromSeconds(12.5));
    }

    [Fact]
    public async Task Load_infers_a_paused_run_for_legacy_sessions_with_processed_and_remaining_findings()
    {
        var store = new InMemoryScanSessionStore();
        var handler = new ScanSessionHandler(store, new FakeClock());
        var processed = Finding(@"C:\test\root\app\bin", CleanupDecision.Recycle) with { Status = FindingStatus.Recycled };
        var remaining = Finding(@"C:\test\root\lib\bin", CleanupDecision.Recycle);
        store.Save(new ScanSession
        {
            ProfileId = "p1",
            Findings = [processed, remaining],
        });

        (await handler.LoadAsync("p1"))!.CleanupPausedForLater.Should().BeTrue();
    }

    [Fact]
    public async Task Save_with_no_findings_deletes_the_saved_session()
    {
        var store = new InMemoryScanSessionStore();
        var handler = new ScanSessionHandler(store, new FakeClock());
        await handler.SaveAsync("p1", [Finding(@"C:\test\root\app\bin", CleanupDecision.Keep)], [], [], TimeSpan.FromSeconds(5));
        store.SaveCalls.Should().Be(1);

        await handler.SaveAsync("p1", [], [], [], TimeSpan.Zero);

        store.Load("p1").Should().BeNull();
        store.DeletedProfileIds.Should().Contain("p1");
    }

    [Fact]
    public async Task Load_and_Delete_ignore_blank_profile_ids_and_missing_sessions()
    {
        var store = new InMemoryScanSessionStore();
        var handler = new ScanSessionHandler(store, new FakeClock());

        (await handler.LoadAsync("  ")).Should().BeNull();
        (await handler.LoadAsync("missing")).Should().BeNull();
        await handler.DeleteAsync(" ");
        await handler.DeleteAsync("missing");

        store.SaveCalls.Should().Be(0);
        store.DeletedProfileIds.Should().Equal("missing");
    }

    [Fact]
    public async Task Save_ignores_blank_profile_id_and_rejects_null_lists()
    {
        var store = new InMemoryScanSessionStore();
        var handler = new ScanSessionHandler(store, new FakeClock());

        await handler.SaveAsync(" ", [Finding(@"C:\test\root\app\bin", CleanupDecision.Keep)], [], [], TimeSpan.Zero);

        store.SaveCalls.Should().Be(0);
        store.Sessions.Should().BeEmpty();
        Action act = () => handler.SaveAsync("p1", null!, [], [], TimeSpan.Zero);
        act.Should().Throw<ArgumentNullException>();
    }

    private static Finding Finding(string path, CleanupDecision decision)
    {
        return new Finding
        {
            Path = path,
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
            Decision = decision,
            Status = FindingStatus.Discovered,
        };
    }
}
