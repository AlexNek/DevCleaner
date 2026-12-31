using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class CleanupHandlerTests
{
    private const string Root = @"C:\test\root";

    [Fact]
    public void BuildConfirmation_summarizes_counts_sizes_warnings_and_acknowledgment()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        AddFile(fs, @"C:\test\root\obj\b.dll", 200);
        AddFile(fs, @"C:\test\root\dist\c.zip", 2100);
        AddFile(fs, @"C:\test\root\junk\big.bin", 300);
        AddFile(fs, @"C:\test\root\keep\k.dll", 400);
        var handler = CreateHandler(fs);
        var profile = Profile(archive: @"D:\archive");

        var confirmation = handler.BuildConfirmation(
            profile,
            new UserSettings(),
            [
                AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle, warnings: ["Warning A"]),
                AnalyzedFinding(fs, @"C:\test\root\obj", CleanupDecision.Recycle, warnings: ["Warning A", "Warning B"]),
                AnalyzedFinding(fs, @"C:\test\root\dist", CleanupDecision.Archive),
                AnalyzedFinding(fs, @"C:\test\root\junk", CleanupDecision.DeletePermanently, warnings: ["Permanent warning"]),
                AnalyzedFinding(fs, @"C:\test\root\keep", CleanupDecision.Keep, warnings: ["Keep warning"]),
            ]);

        confirmation.ArchiveCount.Should().Be(1);
        confirmation.RecycleCount.Should().Be(2);
        confirmation.PermanentDeleteCount.Should().Be(1);
        confirmation.CoveredNestedCount.Should().Be(0);
        confirmation.TotalSizeBytes.Should().Be(3600);
        confirmation.ArchiveDirectory.Should().Be(@"D:\archive");
        confirmation.ArchiveValidationError.Should().BeNull();
        confirmation.SpaceNote.Should().Be(
            "The archive is on a different volume for at least one root: archiving frees space on that source volume.");
        confirmation.RequiresPermanentAcknowledgment.Should().BeTrue();
        confirmation.HasActions.Should().BeTrue();
        confirmation.Warnings.Should().Equal("Warning A", "Warning B", "Permanent warning");
    }

    [Fact]
    public void BuildConfirmation_counts_covered_nested_finding_in_its_outer_action_without_double_counting_size()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\outer\a.bin", 200);
        AddFile(fs, @"C:\test\root\outer\inner\b.bin", 300);
        var handler = CreateHandler(fs);

        var confirmation = handler.BuildConfirmation(
            Profile(),
            new UserSettings(),
            [
                AnalyzedFinding(fs, @"C:\test\root\outer", CleanupDecision.Recycle, warnings: ["Outer warning"]),
                AnalyzedFinding(fs, @"C:\test\root\outer\inner", CleanupDecision.Recycle, warnings: ["Inner warning"]),
            ]);

        confirmation.RecycleCount.Should().Be(2);
        confirmation.CoveredNestedCount.Should().Be(1);
        confirmation.TotalSizeBytes.Should().Be(500);
        confirmation.Warnings.Should().Equal("Outer warning");
        confirmation.SpaceNote.Should().BeNull();
    }

    [Fact]
    public void BuildConfirmation_counts_covered_nested_finding_with_its_outer_folder_action()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\app\dist\a.zip", 200);
        AddFile(fs, @"C:\test\root\app\dist\node_modules\pkg\index.js", 300);
        var handler = CreateHandler(fs);

        var confirmation = handler.BuildConfirmation(
            Profile(archive: @"D:\archive"),
            new UserSettings(),
            [
                AnalyzedFinding(fs, @"C:\test\root\app\dist", CleanupDecision.Archive),
                AnalyzedFinding(fs, @"C:\test\root\app\dist\node_modules", CleanupDecision.Recycle),
            ]);

        confirmation.ArchiveCount.Should().Be(2);
        confirmation.RecycleCount.Should().Be(0);
        confirmation.CoveredNestedCount.Should().Be(1);
        confirmation.TotalSizeBytes.Should().Be(500);
    }

    [Fact]
    public void BuildConfirmation_counts_deeply_nested_findings_with_the_outermost_action()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\outer\a.bin", 100);
        AddFile(fs, @"C:\test\root\outer\inner\b.bin", 50);
        AddFile(fs, @"C:\test\root\outer\inner\deep\c.bin", 25);
        var handler = CreateHandler(fs);

        var confirmation = handler.BuildConfirmation(
            Profile(),
            new UserSettings(),
            [
                AnalyzedFinding(fs, @"C:\test\root\outer", CleanupDecision.Recycle),
                AnalyzedFinding(fs, @"C:\test\root\outer\inner", CleanupDecision.Recycle),
                AnalyzedFinding(fs, @"C:\test\root\outer\inner\deep", CleanupDecision.Recycle),
            ]);

        confirmation.RecycleCount.Should().Be(3);
        confirmation.CoveredNestedCount.Should().Be(2);
        confirmation.TotalSizeBytes.Should().Be(175);
    }

    [Fact]
    public void BuildConfirmation_reports_same_volume_space_note()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\dist\c.zip", 100);
        var handler = CreateHandler(fs);

        var confirmation = handler.BuildConfirmation(
            Profile(archive: @"C:\archive"),
            new UserSettings(),
            [AnalyzedFinding(fs, @"C:\test\root\dist", CleanupDecision.Archive)]);

        confirmation.SpaceNote.Should().Be(
            "The archive is on the same volume as the scanned root(s): archiving reorganizes files but does not free disk space.");
        confirmation.ArchiveValidationError.Should().BeNull();
    }

    [Fact]
    public void BuildConfirmation_uses_the_injected_archive_handler_for_the_space_note()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\dist\c.zip", 100);
        var handler = CreateHandler(fs, archiveHandler: new FakeArchiveHandler());

        var confirmation = handler.BuildConfirmation(
            Profile(archive: @"D:\archive"),
            new UserSettings(),
            [AnalyzedFinding(fs, @"C:\test\root\dist", CleanupDecision.Archive)]);

        confirmation.SpaceNote.Should().Be("Fake injected space note.");
    }

    [Fact]
    public void BuildConfirmation_adds_archive_validation_error_to_warnings()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\dist\c.zip", 100);
        var handler = CreateHandler(fs);
        const string expectedError =
            @"Archive directory is inside scanned root 'C:\test\root' but is not excluded; add it to exclusions or choose another location.";

        var confirmation = handler.BuildConfirmation(
            Profile(archive: @"C:\test\root\archive"),
            new UserSettings(),
            [AnalyzedFinding(fs, @"C:\test\root\dist", CleanupDecision.Archive, warnings: ["Template warning"])]);

        confirmation.ArchiveCount.Should().Be(1);
        confirmation.ArchiveDirectory.Should().Be(@"C:\test\root\archive");
        confirmation.ArchiveValidationError.Should().Be(expectedError);
        confirmation.Warnings.Should().Equal("Template warning", $"Archive directory refused: {expectedError}");
        confirmation.HasActions.Should().BeTrue();
    }

    [Fact]
    public void BuildConfirmation_without_actions_has_empty_summary()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\keep\k.dll", 400);
        var handler = CreateHandler(fs);

        var confirmation = handler.BuildConfirmation(
            Profile(),
            new UserSettings(),
            [AnalyzedFinding(fs, @"C:\test\root\keep", CleanupDecision.Keep, warnings: ["Keep warning"])]);

        confirmation.HasActions.Should().BeFalse();
        confirmation.ArchiveCount.Should().Be(0);
        confirmation.RecycleCount.Should().Be(0);
        confirmation.PermanentDeleteCount.Should().Be(0);
        confirmation.CoveredNestedCount.Should().Be(0);
        confirmation.TotalSizeBytes.Should().Be(0);
        confirmation.Warnings.Should().BeEmpty();
        confirmation.RequiresPermanentAcknowledgment.Should().BeFalse();
        confirmation.SpaceNote.Should().BeNull();
    }

    [Fact]
    public void Execute_without_actions_records_no_history()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\keep\k.dll", 400);
        var recycleBin = new FakeRecycleBin();
        var history = new InMemoryHistoryStore();
        var handler = CreateHandler(fs, recycleBin, history: history);
        var finding = AnalyzedFinding(fs, @"C:\test\root\keep", CleanupDecision.Keep);

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.RunId.Should().BeNull();
        result.Entries.Should().BeEmpty();
        result.Findings.Should().ContainSingle().Which.Should().BeSameAs(finding);
        result.WasCancelled.Should().BeFalse();
        history.Runs.Should().BeEmpty();
        history.RetentionArguments.Should().BeEmpty();
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_recycle_updates_findings_records_history_and_reports_progress()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        AddFile(fs, @"C:\test\root\obj\b.dll", 200);
        var recycleBin = new FakeRecycleBin();
        var history = new InMemoryHistoryStore();
        history.AppendRun(
            new CleanupRunRecord { Id = "old-1", StartedUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
            10);
        history.AppendRun(
            new CleanupRunRecord { Id = "old-2", StartedUtc = new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc) },
            10);
        var handler = CreateHandler(fs, recycleBin, history: history);
        var progress = new RecordingProgress<CleanupProgress>();
        var bin = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        var obj = AnalyzedFinding(fs, @"C:\test\root\obj", CleanupDecision.Recycle);

        var result = handler.Execute(
            Request(settings: new UserSettings { HistoryRetentionRuns = 2 }, findings: [bin, obj]),
            progress,
            CancellationToken.None);

        result.RunId.Should().MatchRegex("^run-20260115-120000-[0-9a-f]{8}$");
        result.WasCancelled.Should().BeFalse();
        result.Entries.Should().HaveCount(2);
        result.RecycledCount.Should().Be(2);
        result.MovedCount.Should().Be(0);
        result.ProcessedSizeBytes.Should().Be(1200);
        var binEntry = result.Entries[0];
        binEntry.TimestampUtc.Should().Be(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc));
        binEntry.RootPath.Should().Be(Root);
        binEntry.CandidatePath.Should().Be(@"C:\test\root\bin");
        binEntry.SourceName.Should().Be(".NET / C#");
        binEntry.Decision.Should().Be(CleanupDecision.Recycle);
        binEntry.Outcome.Should().Be(ActionOutcome.Recycled);
        binEntry.SizeBytes.Should().Be(1000);
        binEntry.FileCount.Should().Be(1);
        binEntry.FailureReason.Should().BeNull();
        binEntry.ArchiveDestination.Should().BeNull();
        result.Findings[0].Status.Should().Be(FindingStatus.Recycled);
        result.Findings[0].FailureReason.Should().BeNull();
        result.Findings[1].Status.Should().Be(FindingStatus.Recycled);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\bin", @"C:\test\root\obj");

        history.RetentionArguments.Last().Should().Be(2);
        history.Runs.Should().HaveCount(2);
        history.Runs[0].Id.Should().Be(result.RunId);
        history.Runs[0].ProfileName.Should().Be("My profile");
        history.Runs[0].StartedUtc.Should().Be(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc));
        history.Runs[0].CompletedUtc.Should().Be(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc));
        history.Runs[0].Entries.Should().HaveCount(2);
        history.Runs[1].Id.Should().Be("old-2");

        progress.Reports.Should().HaveCount(2);
        progress.Reports[0].Should().Be(new CleanupProgress(1, 2, @"C:\test\root\bin", ActionOutcome.Recycled, null));
        progress.Reports[1].Should().Be(new CleanupProgress(2, 2, @"C:\test\root\obj", ActionOutcome.Recycled, null));
    }

    [Fact]
    public void Execute_recycle_failure_is_recorded_without_fallback()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin { Result = OperationResult.Fail("Recycle Bin failed: locked.") };
        var permanent = new FakePermanentDeletion();
        var archive = new FakeArchiveService();
        var handler = CreateHandler(fs, recycleBin, permanent, archive);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        var entry = result.Entries.Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(ActionOutcome.Failed);
        entry.FailureReason.Should().Be("Recycle Bin failed: locked.");
        result.FailedCount.Should().Be(1);
        result.Findings[0].Status.Should().Be(FindingStatus.Failed);
        result.Findings[0].FailureReason.Should().Be("Recycle Bin failed: locked.");
        recycleBin.RecycledPaths.Should().ContainSingle();
        permanent.DeletedPaths.Should().BeEmpty();
        archive.Moves.Should().BeEmpty();
    }

    [Fact]
    public void Execute_permanent_deletion_requires_acknowledgment()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\junk\big.bin", 300);
        var permanent = new FakePermanentDeletion();
        var handler = CreateHandler(fs, permanentDeletion: permanent);
        var profile = Profile(allowPermanent: true);
        var finding = AnalyzedFinding(fs, @"C:\test\root\junk", CleanupDecision.DeletePermanently);

        var skipped = handler.Execute(
            Request(profile: profile, acknowledged: false, findings: [finding]),
            null,
            CancellationToken.None);

        skipped.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        skipped.Entries[0].FailureReason.Should().Be("Permanent deletion was not acknowledged; skipped.");
        skipped.Findings[0].Status.Should().Be(FindingStatus.Skipped);
        permanent.DeletedPaths.Should().BeEmpty();

        var removed = handler.Execute(
            Request(profile: profile, acknowledged: true, findings: [finding]),
            null,
            CancellationToken.None);

        removed.Entries[0].Outcome.Should().Be(ActionOutcome.Removed);
        removed.Entries[0].FailureReason.Should().BeNull();
        removed.Findings[0].Status.Should().Be(FindingStatus.Removed);
        removed.RemovedCount.Should().Be(1);
        permanent.DeletedPaths.Should().Equal(@"C:\test\root\junk");
    }

    [Fact]
    public void Execute_permanent_deletion_is_skipped_when_profile_disallows_it()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\junk\big.bin", 300);
        var permanent = new FakePermanentDeletion();
        var handler = CreateHandler(fs, permanentDeletion: permanent);
        var finding = AnalyzedFinding(fs, @"C:\test\root\junk", CleanupDecision.DeletePermanently);

        var result = handler.Execute(
            Request(profile: Profile(allowPermanent: false), acknowledged: true, findings: [finding]),
            null,
            CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be("Permanent deletion is disabled for this profile.");
        permanent.DeletedPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_skips_candidate_changed_since_scanning()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        fs.AddFile(@"C:\test\root\bin\b.dll", 50);

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        var entry = result.Entries.Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(ActionOutcome.Skipped);
        entry.FailureReason.Should().Be("Candidate changed since scanning; skipped.");
        entry.SizeBytes.Should().Be(150);
        entry.FileCount.Should().Be(2);
        result.Findings[0].Status.Should().Be(FindingStatus.Skipped);
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_skips_candidate_whose_last_write_changed()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        fs.AddFile(@"C:\test\root\bin\a.dll", 100, new DateTime(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc));

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be("Candidate changed since scanning; skipped.");
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_skips_when_protected_content_appears_during_revalidation()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        fs.AddFile(@"C:\test\root\bin\Program.cs", 50);

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be(
            "Blocked: protected content found during revalidation (source file 'Program.cs' at 'C:\\test\\root\\bin\\Program.cs'); skipped.");
        result.Entries[0].SizeBytes.Should().Be(150);
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_skips_when_reparse_point_appears_during_revalidation()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        fs.AddReparseDirectory(@"C:\test\root\bin\link");

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be(
            "Blocked: reparse point found during revalidation (reparse point 'C:\\test\\root\\bin\\link'); skipped.");
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_skips_when_candidate_becomes_inaccessible()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        fs.SetReadError(@"C:\test\root\bin", "Denied.");

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be("Candidate could not be re-read: Denied.; skipped.");
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_skips_when_candidate_no_longer_exists()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        fs.RemoveDirectory(@"C:\test\root\bin");

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be("Candidate no longer exists; skipped.");
        result.Entries[0].SizeBytes.Should().Be(100);
        result.Entries[0].FileCount.Should().Be(1);
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_skips_excluded_candidate()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        var profile = Profile() with { Exclusions = [@"C:\test\root\bin"] };

        var result = handler.Execute(Request(profile: profile, findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be("Candidate is excluded and was skipped.");
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_refuses_candidate_that_is_the_root_itself()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, Root, CleanupDecision.Recycle);

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be("Refusing to act on a configured root itself.");
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_cancels_remaining_items_when_token_already_cancelled()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = handler.Execute(Request(findings: [finding]), null, cts.Token);

        result.WasCancelled.Should().BeTrue();
        result.CancelledCount.Should().Be(1);
        result.Entries[0].Outcome.Should().Be(ActionOutcome.Cancelled);
        result.Entries[0].FailureReason.Should().Be("Cancelled before processing.");
        result.Findings[0].Status.Should().Be(FindingStatus.Discovered);
        result.Findings[0].Decision.Should().Be(CleanupDecision.Recycle);
        result.Findings[0].FailureReason.Should().BeNull();
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_cancellation_mid_run_marks_remaining_items_cancelled()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        AddFile(fs, @"C:\test\root\obj\b.dll", 200);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var bin = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        var obj = AnalyzedFinding(fs, @"C:\test\root\obj", CleanupDecision.Recycle);
        using var cts = new CancellationTokenSource();
        recycleBin.OnRecycle = _ => cts.Cancel();

        var result = handler.Execute(Request(findings: [bin, obj]), null, cts.Token);

        result.WasCancelled.Should().BeTrue();
        result.RecycledCount.Should().Be(1);
        result.CancelledCount.Should().Be(1);
        result.Entries[0].Outcome.Should().Be(ActionOutcome.Recycled);
        result.Entries[1].Outcome.Should().Be(ActionOutcome.Cancelled);
        result.Entries[1].FailureReason.Should().Be("Cancelled before processing.");
        result.Findings.Single(f => f.Path == @"C:\test\root\bin").Status.Should().Be(FindingStatus.Recycled);
        result.Findings.Single(f => f.Path == @"C:\test\root\obj").Status.Should().Be(FindingStatus.Discovered);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\bin");
    }

    [Fact]
    public async Task Execute_waits_at_the_pause_gate_between_items_until_resumed()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        AddFile(fs, @"C:\test\root\obj\b.dll", 200);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var bin = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        var obj = AnalyzedFinding(fs, @"C:\test\root\obj", CleanupDecision.Recycle);
        using var pause = new PauseGate();
        pause.Pause();

        var run = Task.Run(() => handler.Execute(Request(findings: [bin, obj]), null, CancellationToken.None, pause));

        (await Task.WhenAny(run, Task.Delay(TimeSpan.FromMilliseconds(200)))).Should().NotBe(run);
        recycleBin.RecycledPaths.Should().BeEmpty();

        pause.Resume();

        var result = await run.WaitAsync(TimeSpan.FromSeconds(10));
        result.RecycledCount.Should().Be(2);
        result.WasCancelled.Should().BeFalse();
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\bin", @"C:\test\root\obj");
    }

    [Fact]
    public async Task Execute_finishes_the_current_item_then_holds_at_the_pause_gate_before_the_next()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        AddFile(fs, @"C:\test\root\obj\b.dll", 200);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var bin = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        var obj = AnalyzedFinding(fs, @"C:\test\root\obj", CleanupDecision.Recycle);
        using var pause = new PauseGate();
        using var firstProcessed = new ManualResetEventSlim(false);
        recycleBin.OnRecycle = _ =>
        {
            pause.Pause();
            firstProcessed.Set();
        };

        var run = Task.Run(() => handler.Execute(Request(findings: [bin, obj]), null, CancellationToken.None, pause));

        firstProcessed.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        (await Task.WhenAny(run, Task.Delay(TimeSpan.FromMilliseconds(200)))).Should().NotBe(run);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\bin");

        pause.Resume();

        var result = await run.WaitAsync(TimeSpan.FromSeconds(10));
        result.RecycledCount.Should().Be(2);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\bin", @"C:\test\root\obj");
    }

    [Fact]
    public async Task Execute_cancelled_while_paused_marks_remaining_items_cancelled_without_recycling()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        using var pause = new PauseGate();
        pause.Pause();
        using var cts = new CancellationTokenSource();

        var run = Task.Run(() => handler.Execute(Request(findings: [finding]), null, cts.Token, pause));
        (await Task.WhenAny(run, Task.Delay(TimeSpan.FromMilliseconds(200)))).Should().NotBe(run);

        cts.Cancel();

        var result = await run.WaitAsync(TimeSpan.FromSeconds(10));
        result.WasCancelled.Should().BeTrue();
        result.CancelledCount.Should().Be(1);
        result.Entries[0].Outcome.Should().Be(ActionOutcome.Cancelled);
        result.Entries[0].FailureReason.Should().Be("Cancelled before processing.");
        result.Findings[0].Status.Should().Be(FindingStatus.Discovered);
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_stop_for_later_before_first_item_leaves_items_actionable_and_records_no_history_run()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        var recycleBin = new FakeRecycleBin();
        var history = new InMemoryHistoryStore();
        var handler = CreateHandler(fs, recycleBin, history: history);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        using var pause = new PauseGate();
        using var held = new ManualResetEventSlim(false);
        pause.Paused += () => held.Set();
        pause.Pause();

        var run = Task.Run(() => handler.Execute(Request(findings: [finding]), null, CancellationToken.None, pause));

        held.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        pause.StopForLater();

        var result = await run.WaitAsync(TimeSpan.FromSeconds(10));
        result.WasPausedForLater.Should().BeTrue();
        result.WasCancelled.Should().BeFalse();
        result.Entries.Should().BeEmpty();
        result.RunId.Should().BeNull();
        history.Runs.Should().BeEmpty();
        result.Findings[0].Status.Should().Be(FindingStatus.Discovered);
        result.Findings[0].Decision.Should().Be(CleanupDecision.Recycle);
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_stop_for_later_after_the_pause_gate_holds_records_only_processed_entries()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        AddFile(fs, @"C:\test\root\obj\b.dll", 200);
        var recycleBin = new FakeRecycleBin();
        var history = new InMemoryHistoryStore();
        var handler = CreateHandler(fs, recycleBin, history: history);
        var bin = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        var obj = AnalyzedFinding(fs, @"C:\test\root\obj", CleanupDecision.Recycle);
        using var pause = new PauseGate();
        using var held = new ManualResetEventSlim(false);
        pause.Paused += () => held.Set();
        recycleBin.OnRecycle = _ => pause.Pause();

        var run = Task.Run(() => handler.Execute(Request(findings: [bin, obj]), null, CancellationToken.None, pause));

        held.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\bin");
        pause.StopForLater();

        var result = await run.WaitAsync(TimeSpan.FromSeconds(10));
        result.WasPausedForLater.Should().BeTrue();
        result.WasCancelled.Should().BeFalse();
        result.RecycledCount.Should().Be(1);
        result.CancelledCount.Should().Be(0);
        result.Entries.Should().ContainSingle().Which.CandidatePath.Should().Be(@"C:\test\root\bin");
        result.RunId.Should().NotBeNull();
        var recorded = history.Runs.Should().ContainSingle().Subject;
        recorded.Entries.Should().ContainSingle().Which.CandidatePath.Should().Be(@"C:\test\root\bin");
        result.Findings.Single(f => f.Path == @"C:\test\root\bin").Status.Should().Be(FindingStatus.Recycled);
        var remaining = result.Findings.Single(f => f.Path == @"C:\test\root\obj");
        remaining.Status.Should().Be(FindingStatus.Discovered);
        remaining.Decision.Should().Be(CleanupDecision.Recycle);
        remaining.FailureReason.Should().BeNull();
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\bin");
    }

    [Fact]
    public void Execute_stop_for_later_during_the_last_item_completes_normally()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        var recycleBin = new FakeRecycleBin();
        var history = new InMemoryHistoryStore();
        var handler = CreateHandler(fs, recycleBin, history: history);
        var finding = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle);
        using var pause = new PauseGate();
        recycleBin.OnRecycle = _ => pause.StopForLater();

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None, pause);

        result.WasPausedForLater.Should().BeFalse();
        result.WasCancelled.Should().BeFalse();
        result.RecycledCount.Should().Be(1);
        result.RunId.Should().NotBeNull();
        history.Runs.Should().ContainSingle();
        result.Findings[0].Status.Should().Be(FindingStatus.Recycled);
    }

    [Fact]
    public void Execute_does_not_replan_findings_already_processed_by_an_earlier_run()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        AddFile(fs, @"C:\test\root\obj\b.dll", 200);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var processed = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle) with { Status = FindingStatus.Recycled };
        var remaining = AnalyzedFinding(fs, @"C:\test\root\obj", CleanupDecision.Recycle);

        var result = handler.Execute(Request(findings: [processed, remaining]), null, CancellationToken.None);

        result.Entries.Should().ContainSingle().Which.CandidatePath.Should().Be(@"C:\test\root\obj");
        result.RecycledCount.Should().Be(1);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\obj");
    }

    [Fact]
    public void BuildConfirmation_ignores_findings_already_processed_by_an_earlier_run()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 1000);
        var handler = CreateHandler(fs);
        var recycled = AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle) with { Status = FindingStatus.Recycled };

        var confirmation = handler.BuildConfirmation(Profile(), new UserSettings(), [recycled]);

        confirmation.HasActions.Should().BeFalse();
        confirmation.RecycleCount.Should().Be(0);
        confirmation.TotalSizeBytes.Should().Be(0);
    }

    [Fact]
    public void Execute_skips_nested_finding_covered_by_selected_outer_folder()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\outer\a.bin", 200);
        AddFile(fs, @"C:\test\root\outer\inner\b.bin", 300);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var outer = AnalyzedFinding(fs, @"C:\test\root\outer", CleanupDecision.Recycle);
        var inner = AnalyzedFinding(fs, @"C:\test\root\outer\inner", CleanupDecision.Recycle);

        var result = handler.Execute(Request(findings: [inner, outer]), null, CancellationToken.None);

        result.Entries.Should().HaveCount(2);
        result.Entries[0].CandidatePath.Should().Be(@"C:\test\root\outer");
        result.Entries[0].Outcome.Should().Be(ActionOutcome.Recycled);
        result.Entries[1].CandidatePath.Should().Be(@"C:\test\root\outer\inner");
        result.Entries[1].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[1].FailureReason.Should().Be(
            "Covered by the selected outer folder 'C:\\test\\root\\outer'; nested finding not processed separately.");
        result.Entries[1].SizeBytes.Should().Be(300);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\outer");
        result.Findings.Single(f => f.Path == @"C:\test\root\outer").Status.Should().Be(FindingStatus.Recycled);
        result.Findings.Single(f => f.Path == @"C:\test\root\outer\inner").Status.Should().Be(FindingStatus.Skipped);
    }

    [Fact]
    public void Execute_archive_moves_candidate_and_records_destination()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\app\dist\a.zip", 100);
        var archive = new FakeArchiveService();
        var handler = CreateHandler(fs, archiveService: archive);
        var finding = AnalyzedFinding(fs, @"C:\test\root\app\dist", CleanupDecision.Archive);

        var result = handler.Execute(
            Request(profile: Profile(archive: @"D:\archive"), findings: [finding]),
            null,
            CancellationToken.None);

        archive.Moves.Should().Equal((@"C:\test\root\app\dist", @"D:\archive\root\app\dist"));
        var entry = result.Entries.Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(ActionOutcome.Moved);
        entry.Decision.Should().Be(CleanupDecision.Archive);
        entry.ArchiveDestination.Should().Be(@"D:\archive\root\app\dist");
        entry.FailureReason.Should().BeNull();
        entry.SizeBytes.Should().Be(100);
        result.MovedCount.Should().Be(1);
        result.Findings[0].Status.Should().Be(FindingStatus.Archived);
        result.Findings[0].FailureReason.Should().BeNull();
    }

    [Fact]
    public void Execute_archive_collision_is_skipped_without_overwrite()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\app\dist\a.zip", 100);
        var archive = new FakeArchiveService { Result = ArchiveMoveResult.Collision() };
        var handler = CreateHandler(fs, archiveService: archive);
        var finding = AnalyzedFinding(fs, @"C:\test\root\app\dist", CleanupDecision.Archive);

        var result = handler.Execute(
            Request(profile: Profile(archive: @"D:\archive"), findings: [finding]),
            null,
            CancellationToken.None);

        var entry = result.Entries.Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(ActionOutcome.Skipped);
        entry.FailureReason.Should().Be(
            "Archive destination already exists; skipped (existing archive content is never overwritten).");
        result.Findings[0].Status.Should().Be(FindingStatus.Skipped);
        result.FailedCount.Should().Be(0);
    }

    [Fact]
    public void Execute_archive_without_configured_directory_fails()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\app\dist\a.zip", 100);
        var archive = new FakeArchiveService();
        var handler = CreateHandler(fs, archiveService: archive);
        var finding = AnalyzedFinding(fs, @"C:\test\root\app\dist", CleanupDecision.Archive);

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        var entry = result.Entries.Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(ActionOutcome.Failed);
        entry.FailureReason.Should().Be("No archive directory is configured; skipped.");
        result.Findings[0].Status.Should().Be(FindingStatus.Failed);
        archive.Moves.Should().BeEmpty();
    }

    [Fact]
    public void Execute_archive_location_refused_is_skipped()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\dist\a.zip", 100);
        var archive = new FakeArchiveService();
        var handler = CreateHandler(fs, archiveService: archive);
        var finding = AnalyzedFinding(fs, @"C:\test\root\dist", CleanupDecision.Archive);

        var result = handler.Execute(
            Request(profile: Profile(archive: @"C:\test\root\archive"), findings: [finding]),
            null,
            CancellationToken.None);

        var entry = result.Entries.Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(ActionOutcome.Skipped);
        entry.FailureReason.Should().Be(
            @"Archive directory refused: Archive directory is inside scanned root 'C:\test\root' but is not excluded; add it to exclusions or choose another location.");
        archive.Moves.Should().BeEmpty();
    }

    [Fact]
    public void Execute_archive_move_failure_is_recorded_as_failed()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\app\dist\a.zip", 100);
        var archive = new FakeArchiveService { Result = ArchiveMoveResult.Fail("Archive move failed: disk full.") };
        var handler = CreateHandler(fs, archiveService: archive);
        var finding = AnalyzedFinding(fs, @"C:\test\root\app\dist", CleanupDecision.Archive);

        var result = handler.Execute(
            Request(profile: Profile(archive: @"D:\archive"), findings: [finding]),
            null,
            CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Failed);
        result.Entries[0].FailureReason.Should().Be("Archive move failed: disk full.");
        result.Findings[0].Status.Should().Be(FindingStatus.Failed);
    }

    [Fact]
    public void Execute_allows_source_files_in_dependency_folder()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\index.js", 100);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\Program.cs", 50);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var measure = fs.MeasureDirectory(@"C:\test\root\web\node_modules", ProtectedContentCheck.DependencyFolder, CancellationToken.None);
        var finding = new Finding
        {
            Path = @"C:\test\root\web\node_modules",
            RootPath = Root,
            TemplateId = "javascript-typescript",
            TemplateName = "JavaScript / TypeScript",
            IsDependencyFolder = true,
            IsConfirmed = true,
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Recycle,
            SizeBytes = measure.SizeBytes,
            FileCount = measure.FileCount,
            LastWriteUtc = measure.LastWriteUtc,
        };

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Recycled);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\web\node_modules");
    }

    [Fact]
    public void Execute_allows_package_solution_in_confirmed_dependency_folder_under_balanced_profile()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\example\fullbench-dll.sln", 40);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\index.js", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = DependencyFinding(fs, ProtectedContentCheck.PackageContent);
        var profile = Profile() with { ProtectionLevel = ProtectionLevel.Balanced };

        var result = handler.Execute(Request(profile: profile, findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Recycled);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\web\node_modules");
    }

    [Fact]
    public void Execute_skips_package_solution_in_confirmed_dependency_folder_under_paranoid_profile()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\example\fullbench-dll.sln", 40);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\index.js", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = DependencyFinding(fs, ProtectedContentCheck.PackageContent);
        var profile = Profile() with { ProtectionLevel = ProtectionLevel.Paranoid };

        var result = handler.Execute(Request(profile: profile, findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be(
            "Blocked: protected content found during revalidation (project/solution file 'fullbench-dll.sln' at 'C:\\test\\root\\web\\node_modules\\pkg\\example\\fullbench-dll.sln'); skipped.");
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    [Fact]
    public void Execute_allows_source_files_in_confirmed_generated_output()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        fs.AddFile(@"C:\test\root\app\bin\Program.cs", 50);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\app\bin", CleanupDecision.Recycle, generatedOutput: true);

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Recycled);
        recycleBin.RecycledPaths.Should().Equal(@"C:\test\root\app\bin");
    }

    [Fact]
    public void Execute_skips_confirmed_generated_output_when_version_control_metadata_appears_during_revalidation()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        var recycleBin = new FakeRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var finding = AnalyzedFinding(fs, @"C:\test\root\app\bin", CleanupDecision.Recycle, generatedOutput: true);
        fs.AddFile(@"C:\test\root\app\bin\.svn\entries", 10);

        var result = handler.Execute(Request(findings: [finding]), null, CancellationToken.None);

        result.Entries[0].Outcome.Should().Be(ActionOutcome.Skipped);
        result.Entries[0].FailureReason.Should().Be(
            "Blocked: protected content found during revalidation (version-control metadata '.svn' at 'C:\\test\\root\\app\\bin\\.svn'); skipped.");
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    private static CleanupHandler CreateHandler(
        FakeFileSystem fs,
        FakeRecycleBin? recycleBin = null,
        FakePermanentDeletion? permanentDeletion = null,
        FakeArchiveService? archiveService = null,
        InMemoryHistoryStore? history = null,
        IArchiveHandler? archiveHandler = null)
    {
        return new CleanupHandler(
            fs,
            recycleBin ?? new FakeRecycleBin(),
            permanentDeletion ?? new FakePermanentDeletion(),
            archiveService ?? new FakeArchiveService(),
            history ?? new InMemoryHistoryStore(),
            archiveHandler ?? new ArchiveHandler(new FakeEnvironment()),
            new FakeClock(),
            NullLogger<CleanupHandler>.Instance);
    }

    private static void AddFile(FakeFileSystem fs, string path, long size, DateTime? lastWriteUtc = null)
    {
        fs.AddFile(path, size, lastWriteUtc ?? new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    private static Finding AnalyzedFinding(
        FakeFileSystem fs,
        string path,
        CleanupDecision decision,
        string? rootPath = null,
        IReadOnlyList<string>? warnings = null,
        bool generatedOutput = false)
    {
        var root = rootPath ?? Root;
        var measure = fs.MeasureDirectory(path, ProtectedContentCheck.Full, CancellationToken.None);
        return new Finding
        {
            Path = path,
            RootPath = root,
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsConfirmed = true,
            IsGeneratedOutput = generatedOutput,
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = decision,
            SizeBytes = measure.SizeBytes,
            FileCount = measure.FileCount,
            LastWriteUtc = measure.LastWriteUtc,
            Warnings = warnings ?? [],
        };
    }

    private static Finding DependencyFinding(FakeFileSystem fs, ProtectedContentCheck check)
    {
        const string path = @"C:\test\root\web\node_modules";
        var measure = fs.MeasureDirectory(path, check, CancellationToken.None);
        return new Finding
        {
            Path = path,
            RootPath = Root,
            TemplateId = "javascript-typescript",
            TemplateName = "JavaScript / TypeScript",
            IsDependencyFolder = true,
            IsConfirmed = true,
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Recycle,
            SizeBytes = measure.SizeBytes,
            FileCount = measure.FileCount,
            LastWriteUtc = measure.LastWriteUtc,
        };
    }

    private static Profile Profile(string? archive = null, bool allowPermanent = false)
    {
        return new Profile
        {
            Id = "p",
            Name = "My profile",
            Roots = [new RootConfiguration { Path = Root }],
            ArchiveDirectory = archive,
            AllowPermanentDeletion = allowPermanent,
        };
    }

    private static CleanupRequest Request(
        Profile? profile = null,
        UserSettings? settings = null,
        bool acknowledged = false,
        params Finding[] findings)
    {
        return new CleanupRequest
        {
            Profile = profile ?? Profile(),
            Settings = settings ?? new UserSettings(),
            Findings = findings,
            PermanentDeletionAcknowledged = acknowledged,
        };
    }

    private sealed class FakeArchiveHandler : IArchiveHandler
    {
        public string? DescribeSpaceImpact(string? archiveDirectory, IReadOnlyList<string> sourceRootPaths)
            => "Fake injected space note.";
    }
}
