using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Wpf.Ui.Controls;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class MainViewModelTests
{
    private const string SummaryTail = "Nested findings are covered by their outer folder and never counted twice.";

    [Fact]
    public void Construction_initializes_profile_findings_and_history_without_saving_settings()
    {
        var harness = new MainHarness();
        var main = harness.Main;

        main.Progress.StatusText.Should().Be(
            "Configure roots and templates, then run Scan.");
        harness.SettingsStore.SaveCalls.Should().Be(0);
        harness.Profiles.SaveCalls.Should().Be(1);
        main.ProfileEditor.SelectedProfile!.Id.Should().Be("p1");
        main.ProfileEditor.Fields.ProfileName.Should().Be("Work");
        main.Findings.TotalCount.Should().Be(0);
        main.IsBusy.Should().BeFalse();
        main.IsIdle.Should().BeTrue();
    }

    [Fact]
    public async Task Cleanup_command_text_counts_marked_findings()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        main.CleanupCommandText.Should().Be("Clean up marked…");
        await main.ScanCommand.ExecuteAsync(null);
        var changed = false;
        main.PropertyChanged += (_, e) => changed |= e.PropertyName == nameof(MainViewModel.CleanupCommandText);

        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;

        main.CleanupCommandText.Should().Be("Clean up marked (1)…");
        changed.Should().BeTrue();
    }

    [Fact]
    public async Task Startup_defers_loading_until_InitializeAsync_runs()
    {
        var harness = new MainHarness();
        await harness.Main.ScanCommand.ExecuteAsync(null);
        await harness.FlushAsync();

        var main = harness.CreateMain(initialize: false);

        main.ProfileEditor.Profiles.Should().BeEmpty();
        main.ProfileEditor.SelectedProfile.Should().BeNull();
        main.Findings.TotalCount.Should().Be(0);
        main.IsViewReady.Should().BeFalse();
        main.Progress.StatusText.Should().Be("Loading settings, profiles and saved session…");

        await main.InitializeAsync();
        await main.InitializeAsync();

        main.IsViewReady.Should().BeTrue();
        main.ProfileEditor.SelectedProfile!.Id.Should().Be("p1");
        main.Findings.GetFindings().Should().ContainSingle();
        main.Progress.StatusText.Should().StartWith("Restored discovery session from ");
    }

    [Fact]
    public async Task Scan_populates_findings_warnings_and_status()
    {
        var harness = new MainHarness();
        var main = harness.Main;

        await main.ScanCommand.ExecuteAsync(null);

        main.Findings.TotalCount.Should().Be(1);
        var row = main.Findings.VisibleFindings.Should().ContainSingle().Subject;
        row.Path.Should().Be(@"C:\test\root\app\bin");
        row.TemplateName.Should().Be(".NET / C#");
        row.SizeText.Should().Be("100 B");
        row.FileCountText.Should().Be("1");
        row.MatchText.Should().Be("Confirmed (*.csproj)");
        row.WarningsText.Should().BeEmpty();
        row.StatusText.Should().Be("Discovered");

        var finding = row.Finding;
        finding.ProjectPath.Should().Be(@"C:\test\root\app");
        finding.MarkerMatched.Should().Be("*.csproj");
        finding.FileCount.Should().Be(1);
        finding.SizeBytes.Should().Be(100);
        finding.LastWriteUtc.Should().Be(FakeFileSystem.DefaultTime);
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.Decision.Should().Be(CleanupDecision.Keep);
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.IsFullyAnalyzed.Should().BeTrue();

        main.Warnings.RootWarnings.Should().BeEmpty();
        main.Warnings.ScanWarnings.Should().BeEmpty();
        main.Progress.StatusText.Should().Be(
            "Scan complete in 0.0 s: 1 findings, 1 with a Recycle Bin or Archive suggestion. Review each finding before deciding.");
        main.Findings.SummaryText.Should().Be(
            $"1 findings (1 listed) | 0 rows selected | 0 marked for action, 0 B | {SummaryTail}");
        main.IsScanning.Should().BeFalse();
        main.IsBusy.Should().BeFalse();
        main.IsIdle.Should().BeTrue();
        main.Progress.IsIndeterminate.Should().BeFalse();
        main.Progress.HasElapsed.Should().BeFalse();
        harness.Profiles.SaveCalls.Should().Be(2);
        harness.SettingsStore.SaveCalls.Should().Be(0);
    }

    [Fact]
    public async Task Marking_a_finding_and_recycling_updates_history_progress_and_findings()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);

        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;

        main.Progress.StatusText.Should().Be(@"'C:\test\root\app\bin' marked as Recycle Bin.");
        main.Findings.SummaryText.Should().Be(
            $"1 findings (1 listed) | 0 rows selected | 1 marked for action, 100 B | {SummaryTail}");

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        await main.CleanupCommand.ExecuteAsync(null);

        var confirmation = harness.Dialogs.CleanupConfirmations.Should().ContainSingle().Subject;
        confirmation.ArchiveCount.Should().Be(0);
        confirmation.RecycleCount.Should().Be(1);
        confirmation.PermanentDeleteCount.Should().Be(0);
        confirmation.CoveredNestedCount.Should().Be(0);
        confirmation.TotalSizeBytes.Should().Be(100);
        confirmation.ArchiveDirectory.Should().BeNull();
        confirmation.ArchiveValidationError.Should().BeNull();
        confirmation.SpaceNote.Should().BeNull();
        confirmation.RequiresPermanentAcknowledgment.Should().BeFalse();
        confirmation.Warnings.Should().BeEmpty();
        confirmation.HasActions.Should().BeTrue();
        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin");
        harness.HistoryStore.RetentionArguments.Should().Equal(50);

        var run = harness.HistoryStore.Runs.Should().ContainSingle().Subject;
        run.Id.Should().StartWith("run-20260115-120000-");
        run.ProfileName.Should().Be("Work");
        var entry = run.Entries.Should().ContainSingle().Subject;
        entry.CandidatePath.Should().Be(@"C:\test\root\app\bin");
        entry.RootPath.Should().Be(@"C:\test\root");
        entry.SourceName.Should().Be(".NET / C#");
        entry.Decision.Should().Be(CleanupDecision.Recycle);
        entry.Outcome.Should().Be(ActionOutcome.Recycled);
        entry.SizeBytes.Should().Be(100);
        entry.FileCount.Should().Be(1);
        entry.FailureReason.Should().BeNull();
        entry.ArchiveDestination.Should().BeNull();
        entry.TimestampUtc.Should().Be(harness.Clock.UtcNow);

        var historyRun = main.History.Runs.Should().ContainSingle().Subject;
        historyRun.Run.Id.Should().Be(run.Id);
        main.History.SelectedRun.Should().BeSameAs(historyRun);
        var historyEntry = main.History.SelectedEntries.Should().ContainSingle().Subject;
        historyEntry.DecisionText.Should().Be("Recycle Bin");
        historyEntry.OutcomeText.Should().Be("Recycled");
        historyEntry.SizeText.Should().Be("100 B");
        historyEntry.FileCountText.Should().Be("1");
        historyEntry.NotesText.Should().BeEmpty();

        var updated = main.Findings.GetFindings().Should().ContainSingle().Subject;
        updated.Status.Should().Be(FindingStatus.Recycled);
        updated.FailureReason.Should().BeNull();
        main.Findings.SummaryText.Should().Be(
            $"1 findings (1 listed) | 0 rows selected | 0 marked for action, 0 B | {SummaryTail}");
        main.Progress.StatusText.Should().Be(
            $"Cleanup complete: 1 recycled, 0 archived, 0 permanently deleted, 0 skipped, 0 failed, 0 cancelled; "
            + $"100 B processed. Run '{run.Id}' recorded in local history.");
        main.IsCleaning.Should().BeFalse();
        main.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task Recycle_failure_records_failed_entry_and_status()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Recycle.Result = OperationResult.Fail("recycle denied");
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);

        await main.CleanupCommand.ExecuteAsync(null);

        var run = harness.HistoryStore.Runs.Should().ContainSingle().Subject;
        var entry = run.Entries.Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(ActionOutcome.Failed);
        entry.FailureReason.Should().Be("recycle denied");

        var finding = main.Findings.GetFindings().Should().ContainSingle().Subject;
        finding.Status.Should().Be(FindingStatus.Failed);
        finding.FailureReason.Should().Be("recycle denied");
        main.History.SelectedEntries.Should().ContainSingle().Which.NotesText.Should().Be("recycle denied");
        main.Progress.StatusText.Should().Be(
            $"Cleanup complete: 0 recycled, 0 archived, 0 permanently deleted, 0 skipped, 1 failed, 0 cancelled; "
            + $"100 B processed. Run '{run.Id}' recorded in local history.");
    }

    [Fact]
    public async Task Cleanup_failure_when_history_append_throws_reports_error_and_resets_state()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        harness.HistoryStore.AppendFailureMessage = "history down";

        await main.CleanupCommand.ExecuteAsync(null);

        main.Progress.StatusText.Should().Be("Cleanup failed: history down");
        harness.Dialogs.Messages.Should().ContainSingle();
        harness.Dialogs.Messages[0].Title.Should().Be("Cleanup failed");
        harness.Dialogs.Messages[0].Message.Should().Be("history down");
        main.IsCleaning.Should().BeFalse();
        main.IsBusy.Should().BeFalse();
        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin");
        harness.HistoryStore.Runs.Should().BeEmpty();
        main.History.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task Archive_move_uses_archive_directory_and_reports_different_volume_note()
    {
        var harness = new MainHarness(configure: h => h.Profiles.SaveProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots = [new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = ["dotnet"] }],
            ArchiveDirectory = @"D:\test\archive",
        }));
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Archive;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);

        await main.CleanupCommand.ExecuteAsync(null);

        var confirmation = harness.Dialogs.CleanupConfirmations.Should().ContainSingle().Subject;
        confirmation.ArchiveCount.Should().Be(1);
        confirmation.RecycleCount.Should().Be(0);
        confirmation.TotalSizeBytes.Should().Be(100);
        confirmation.ArchiveDirectory.Should().Be(@"D:\test\archive");
        confirmation.ArchiveValidationError.Should().BeNull();
        confirmation.SpaceNote.Should().Be(
            "The archive is on a different volume for at least one root: archiving frees space on that source volume.");
        confirmation.RequiresPermanentAcknowledgment.Should().BeFalse();
        confirmation.Warnings.Should().BeEmpty();

        var move = harness.Archive.Moves.Should().ContainSingle().Subject;
        move.Source.Should().Be(@"C:\test\root\app\bin");
        move.Destination.Should().Be(@"D:\test\archive\root\app\bin");

        var run = harness.HistoryStore.Runs.Should().ContainSingle().Subject;
        var entry = run.Entries.Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(ActionOutcome.Moved);
        entry.Decision.Should().Be(CleanupDecision.Archive);
        entry.ArchiveDestination.Should().Be(@"D:\test\archive\root\app\bin");
        entry.FailureReason.Should().BeNull();

        var historyEntry = main.History.SelectedEntries.Should().ContainSingle().Subject;
        historyEntry.DecisionText.Should().Be("Move to Archive");
        historyEntry.OutcomeText.Should().Be("Moved");
        historyEntry.NotesText.Should().Be(@"→ D:\test\archive\root\app\bin");

        var finding = main.Findings.GetFindings().Should().ContainSingle().Subject;
        finding.Status.Should().Be(FindingStatus.Archived);
        finding.FailureReason.Should().BeNull();
        main.Progress.StatusText.Should().Be(
            $"Cleanup complete: 0 recycled, 1 archived, 0 permanently deleted, 0 skipped, 0 failed, 0 cancelled; "
            + $"100 B processed. Run '{run.Id}' recorded in local history.");
    }

    [Fact]
    public async Task Permanent_delete_requires_acknowledgment_and_deletes_when_acknowledged()
    {
        var harness = new MainHarness(configure: h => h.Profiles.SaveProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots = [new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = ["dotnet"] }],
            AllowPermanentDeletion = true,
        }));
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.DeletePermanently;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);

        await main.CleanupCommand.ExecuteAsync(null);

        var firstConfirmation = harness.Dialogs.CleanupConfirmations.Should().ContainSingle().Subject;
        firstConfirmation.RequiresPermanentAcknowledgment.Should().BeTrue();
        firstConfirmation.PermanentDeleteCount.Should().Be(1);
        harness.Permanent.DeletedPaths.Should().BeEmpty();
        var skipped = harness.HistoryStore.Runs.Should().ContainSingle().Subject
            .Entries.Should().ContainSingle().Subject;
        skipped.Outcome.Should().Be(ActionOutcome.Skipped);
        skipped.FailureReason.Should().Be("Permanent deletion was not acknowledged; skipped.");
        main.Findings.GetFindings().Should().ContainSingle().Which.Status.Should().Be(FindingStatus.Skipped);
        var firstId = harness.HistoryStore.Runs[0].Id;
        main.Progress.StatusText.Should().Be(
            $"Cleanup complete: 0 recycled, 0 archived, 0 permanently deleted, 1 skipped, 0 failed, 0 cancelled; "
            + $"100 B processed. Run '{firstId}' recorded in local history.");

        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(5);
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.DeletePermanently;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, true);

        await main.CleanupCommand.ExecuteAsync(null);

        harness.Dialogs.CleanupConfirmations.Should().HaveCount(2);
        harness.Dialogs.CleanupConfirmations[1].RequiresPermanentAcknowledgment.Should().BeTrue();
        harness.Permanent.DeletedPaths.Should().Equal(@"C:\test\root\app\bin");
        harness.HistoryStore.Runs.Should().HaveCount(2);
        var secondId = harness.HistoryStore.Runs[0].Id;
        secondId.Should().StartWith("run-20260115-120500-");
        var recorded = harness.HistoryStore.Runs[0].Entries.Should().ContainSingle().Subject;
        recorded.Outcome.Should().Be(ActionOutcome.Removed);
        recorded.Decision.Should().Be(CleanupDecision.DeletePermanently);
        main.Findings.GetFindings().Should().ContainSingle().Which.Status.Should().Be(FindingStatus.Removed);
        main.Progress.StatusText.Should().Be(
            $"Cleanup complete: 0 recycled, 0 archived, 1 permanently deleted, 0 skipped, 0 failed, 0 cancelled; "
            + $"100 B processed. Run '{secondId}' recorded in local history.");
        main.History.Runs.Should().HaveCount(2);
        main.History.Runs[0].Run.Id.Should().Be(secondId);
        main.History.Runs[1].Run.Id.Should().Be(firstId);
    }

    [Fact]
    public async Task Scan_failure_shows_message_and_resets_scanning_state()
    {
        var harness = new MainHarness(wrap: _ => new ExplodingFileSystem(@"C:\test\root", "scan boom"));
        var main = harness.Main;

        await main.ScanCommand.ExecuteAsync(null);

        main.Progress.StatusText.Should().Be("Scan failed: scan boom");
        harness.Dialogs.Messages.Should().ContainSingle();
        harness.Dialogs.Messages[0].Title.Should().Be("Scan failed");
        harness.Dialogs.Messages[0].Message.Should().Be("scan boom");
        main.IsScanning.Should().BeFalse();
        main.IsBusy.Should().BeFalse();
        main.Progress.IsIndeterminate.Should().BeFalse();
        main.Findings.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Cancel_during_scan_requests_cancellation_and_reports_cancelled_status()
    {
        GatedFileSystem? gate = null;
        var harness = new MainHarness(wrap: disk => gate = new GatedFileSystem(disk, @"C:\test\root"));
        using var gated = gate!;
        var main = harness.Main;

        var scanTask = Task.Run(() => main.ScanCommand.ExecuteAsync(null));
        gated.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        main.IsScanning.Should().BeTrue();
        main.IsBusy.Should().BeTrue();
        main.CancelOperationCommand.CanExecute(null).Should().BeTrue();

        main.CancelOperationCommand.Execute(null);

        main.Progress.StatusText.Should().Be("Cancellation requested; finishing the current item…");
        gated.Gate.Set();
        await scanTask;

        main.IsScanning.Should().BeFalse();
        main.IsBusy.Should().BeFalse();
        main.Findings.TotalCount.Should().Be(0);
        main.Progress.StatusText.Should().Be("Scan cancelled after 0.0 s: 0 findings, 0 with a Recycle Bin or Archive suggestion.");
        main.CancelOperationCommand.CanExecute(null).Should().BeFalse();

        main.CancelOperationCommand.Execute(null);
        main.Progress.StatusText.Should().Be("Cancellation requested; finishing the current item…");
    }

    [Fact]
    public async Task Scan_holds_the_busy_guard_while_the_profile_save_runs_so_a_cleanup_cannot_start_alongside_it()
    {
        GatedProfileStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapProfileStore = store => gate = new GatedProfileStore(store));
        gate!.Armed = true;
        var main = harness.Main;

        var scanTask = main.ScanCommand.ExecuteAsync(null);
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        // IsBusy is the only guard between the two runs and neither command carries a CanExecute gate, so the
        // scan must already hold the flag while it is still saving the profile off-thread.
        main.IsScanning.Should().BeTrue();
        main.IsBusy.Should().BeTrue();
        await main.CleanupCommand.ExecuteAsync(null);
        main.IsCleaning.Should().BeFalse();

        gate.Release.Set();
        await scanTask;

        main.IsScanning.Should().BeFalse();
        main.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task Cleanup_holds_the_busy_guard_while_the_profile_save_runs_so_a_scan_cannot_start_alongside_it()
    {
        GatedProfileStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapProfileStore = store => gate = new GatedProfileStore(store));
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        var savesBeforeCleanup = harness.Profiles.SaveCalls;

        gate!.Armed = true;
        var cleanupTask = main.CleanupCommand.ExecuteAsync(null);
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        // The Scan button is bound to IsIdle and neither run carries a CanExecute gate, so the cleanup must already
        // hold the guard while it is still saving the profile and while the confirmation is open. Otherwise the scan
        // clears these findings and deletes the session file, and the confirmed cleanup then writes the older
        // snapshot it captured back over the scan's result.
        main.IsBusy.Should().BeTrue();
        main.IsIdle.Should().BeFalse();

        await main.ScanCommand.ExecuteAsync(null);

        gate.Release.Set();
        await cleanupTask;

        main.IsScanning.Should().BeFalse();
        harness.Profiles.SaveCalls.Should().Be(savesBeforeCleanup + 1);
        main.Findings.GetFindings().Should().ContainSingle().Which.Status.Should().Be(FindingStatus.Recycled);
        main.Progress.StatusText.Should().StartWith("Cleanup complete: 1 recycled");
        main.IsCleaning.Should().BeFalse();
        main.IsBusy.Should().BeFalse();
        main.IsIdle.Should().BeTrue();
    }

    [Fact]
    public async Task A_cleanup_that_faults_during_its_profile_save_gives_the_run_guard_back()
    {
        FaultyProfileStore? faulty = null;
        var harness = new MainHarness(configure: h => h.WrapProfileStore = store =>
        {
            faulty = new FaultyProfileStore(store);
            return faulty;
        });
        var main = harness.Main;
        await main.PendingProfileSync;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        faulty!.ThrowOnSave = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => main.CleanupCommand.ExecuteAsync(null));

        // The reservation taken ahead of the profile save is the only thing keeping a scan out of the cleanup's way.
        // Nothing on the exception path released it, so every later run stayed blocked until the app restarted.
        main.IsBusy.Should().BeFalse("the abandoned cleanup must not keep the run guard");
        main.IsIdle.Should().BeTrue();

        faulty.ThrowOnSave = false;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.TotalCount.Should().Be(1);
    }

    [Fact]
    public void Pause_command_is_disabled_when_idle_and_uses_pause_label()
    {
        var harness = new MainHarness();
        var main = harness.Main;

        main.IsCleanupPaused.Should().BeFalse();
        main.PauseCleanupText.Should().Be("Pause");
        main.PauseCleanupIcon.Should().Be(SymbolRegular.Pause24);
        main.ToggleCleanupPauseCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Cleanup_shows_the_started_item_and_the_running_recycle_counts()
    {
        GatedMeasureFileSystem? gate = null;
        using var inRecycle = new ManualResetEventSlim(false);
        using var releaseRecycle = new ManualResetEventSlim(false);
        var harness = new MainHarness(
            wrap: disk => gate = new GatedMeasureFileSystem(disk, @"C:\test\root\app\bin"),
            configure: h => h.Recycle.OnRecycle = progress =>
            {
                progress?.Report(new RecycleProgress(3, 7));
                inRecycle.Set();
                releaseRecycle.Wait(TimeSpan.FromSeconds(10));
            });
        using var gated = gate!;
        var main = harness.Main;
        await RunHeadlessAsync(() => main.ScanCommand.ExecuteAsync(null));
        foreach (var row in main.Findings.VisibleFindings.ToList())
        {
            row.Decision = CleanupDecision.Recycle;
        }

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        gated.Armed = true;
        var cleanup = Task.Run(() => main.CleanupCommand.ExecuteAsync(null));
        gated.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        await WaitUntilAsync(() => main.Progress.StatusText == @"Verifying (1/1): C:\test\root\app\bin…");

        gated.Gate.Set();
        inRecycle.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        await WaitUntilAsync(() => main.Progress.StatusText == @"Recycling (1/1): C:\test\root\app\bin — 3/7 work points");

        releaseRecycle.Set();
        await cleanup.WaitAsync(TimeSpan.FromSeconds(10));

        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin");
        main.Progress.StatusText.Should().StartWith("Cleanup complete: 1 recycled");
    }

    [Fact]
    public async Task Pause_holds_cleanup_between_items_and_resume_continues_it()
    {
        GatedMeasureFileSystem? gate = null;
        var harness = new MainHarness(
            wrap: disk => gate = new GatedMeasureFileSystem(disk, @"C:\test\root\app\bin"),
            configure: h =>
            {
                h.Disk.AddFile(@"C:\test\root\lib\Lib.csproj", 10);
                h.Disk.AddFile(@"C:\test\root\lib\bin\y.dll", 50);
            });
        using var gated = gate!;
        var main = harness.Main;
        await RunHeadlessAsync(() => main.ScanCommand.ExecuteAsync(null));
        main.Findings.VisibleFindings.Should().HaveCount(2);
        foreach (var row in main.Findings.VisibleFindings.ToList())
        {
            row.Decision = CleanupDecision.Recycle;
        }

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        gated.Armed = true;

        var cleanup = Task.Run(() => main.CleanupCommand.ExecuteAsync(null));
        gated.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        main.IsCleaning.Should().BeTrue();
        main.CancelOperationCommand.CanExecute(null).Should().BeTrue();
        main.ToggleCleanupPauseCommand.CanExecute(null).Should().BeTrue();

        main.ToggleCleanupPauseCommand.Execute(null);

        main.IsCleanupPaused.Should().BeTrue();
        main.PauseCleanupText.Should().Be("Resume");
        main.PauseCleanupIcon.Should().Be(SymbolRegular.Play24);
        main.Progress.StatusText.Should().Be("Pausing after the current item…");

        gated.Gate.Set();
        await WaitUntilAsync(() => main.Progress.StatusText == "Paused at 1/2. Resume to continue.");
        main.Progress.Value.Should().Be(1);
        harness.Recycle.RecycledPaths.Should().ContainSingle();
        (await Task.WhenAny(cleanup, Task.Delay(TimeSpan.FromMilliseconds(200)))).Should().NotBe(cleanup);

        main.ToggleCleanupPauseCommand.Execute(null);

        main.IsCleanupPaused.Should().BeFalse();
        main.PauseCleanupText.Should().Be("Pause");
        main.PauseCleanupIcon.Should().Be(SymbolRegular.Pause24);

        await cleanup.WaitAsync(TimeSpan.FromSeconds(10));

        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin", @"C:\test\root\lib\bin");
        main.IsCleaning.Should().BeFalse();
        main.IsCleanupPaused.Should().BeFalse();
        main.PauseCleanupText.Should().Be("Pause");
        main.ToggleCleanupPauseCommand.CanExecute(null).Should().BeFalse();
        main.Progress.StatusText.Should().StartWith("Cleanup complete: 2 recycled");
        main.Progress.HasElapsed.Should().BeFalse();
    }

    [Fact]
    public async Task Closing_while_paused_saves_processed_items_and_keeps_remaining_findings_for_a_later_run()
    {
        GatedMeasureFileSystem? gate = null;
        var harness = new MainHarness(
            wrap: disk => gate = new GatedMeasureFileSystem(disk, @"C:\test\root\app\bin"),
            configure: h =>
            {
                h.Disk.AddFile(@"C:\test\root\lib\Lib.csproj", 10);
                h.Disk.AddFile(@"C:\test\root\lib\bin\y.dll", 50);
            });
        using var gated = gate!;
        var main = harness.Main;
        await RunHeadlessAsync(() => main.ScanCommand.ExecuteAsync(null));
        main.Findings.VisibleFindings.Should().HaveCount(2);
        foreach (var row in main.Findings.VisibleFindings.ToList())
        {
            row.Decision = CleanupDecision.Recycle;
        }

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        gated.Armed = true;

        var cleanup = Task.Run(() => main.CleanupCommand.ExecuteAsync(null));
        gated.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        main.ToggleCleanupPauseCommand.Execute(null);
        gated.Gate.Set();
        await WaitUntilAsync(() => main.Progress.StatusText == "Paused at 1/2. Resume to continue.");

        await main.StopCleanupForCloseAsync();
        await cleanup.WaitAsync(TimeSpan.FromSeconds(10));

        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin");
        main.IsCleaning.Should().BeFalse();
        main.IsCleanupPaused.Should().BeFalse();
        var run = harness.HistoryStore.Runs.Should().ContainSingle().Subject;
        run.Entries.Should().ContainSingle().Which.CandidatePath.Should().Be(@"C:\test\root\app\bin");
        main.Progress.StatusText.Should().Be(
            $"Cleanup paused: 1 recycled, 0 archived, 0 permanently deleted, 0 skipped, 0 failed; "
            + $"100 B processed. Remaining marked findings stay ready for a later run. Run '{run.Id}' recorded in local history.");

        await harness.FlushAsync();
        var saved = harness.Sessions.Load("p1")!;
        saved.CleanupPausedForLater.Should().BeTrue();
        saved.Findings.Single(f => f.Path == @"C:\test\root\app\bin").Status.Should().Be(FindingStatus.Recycled);
        var stillMarked = saved.Findings.Single(f => f.Path == @"C:\test\root\lib\bin");
        stillMarked.Status.Should().Be(FindingStatus.Discovered);
        stillMarked.Decision.Should().Be(CleanupDecision.Recycle);

        main.Findings.ActionableCount.Should().Be(1);
        main.CleanupCommandText.Should().Be("Resume cleanup (1)…");

        var reopened = harness.CreateMain();
        reopened.Findings.VisibleFindings.Should().HaveCount(2);
        reopened.Findings.ActionableCount.Should().Be(1);
        reopened.CleanupCommandText.Should().Be("Resume cleanup (1)…");
        reopened.Progress.StatusText.Should().StartWith("Restored paused cleanup from ");
        reopened.Progress.StatusText.Should().EndWith(
            "1 findings are still marked. Choose Resume cleanup to continue the remaining items, or Scan to refresh.");
        reopened.Findings.VisibleFindings
            .Single(row => row.Path == @"C:\test\root\lib\bin").Finding.Status.Should().Be(FindingStatus.Discovered);

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        await RunHeadlessAsync(() => reopened.CleanupCommand.ExecuteAsync(null));

        harness.Dialogs.CleanupConfirmations.Should().ContainSingle();
        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin", @"C:\test\root\lib\bin");
        reopened.Progress.StatusText.Should().StartWith(
            "Cleanup complete: 1 recycled, 0 archived, 0 permanently deleted, 0 skipped, 0 failed, 0 cancelled;");
        reopened.Findings.ActionableCount.Should().Be(0);
        reopened.CleanupCommandText.Should().Be("Clean up marked…");
        await harness.FlushAsync();
        harness.Sessions.Load("p1")!.CleanupPausedForLater.Should().BeFalse();
    }

    [Fact]
    public async Task Stop_cleanup_for_close_finishes_the_current_item_and_leaves_the_remaining_marked()
    {
        GatedMeasureFileSystem? gate = null;
        var harness = new MainHarness(
            wrap: disk => gate = new GatedMeasureFileSystem(disk, @"C:\test\root\app\bin"),
            configure: h =>
            {
                h.Disk.AddFile(@"C:\test\root\lib\Lib.csproj", 10);
                h.Disk.AddFile(@"C:\test\root\lib\bin\y.dll", 50);
            });
        using var gated = gate!;
        var main = harness.Main;
        await RunHeadlessAsync(() => main.ScanCommand.ExecuteAsync(null));
        foreach (var row in main.Findings.VisibleFindings.ToList())
        {
            row.Decision = CleanupDecision.Recycle;
        }

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        gated.Armed = true;
        var cleanup = Task.Run(() => main.CleanupCommand.ExecuteAsync(null));
        gated.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        var stop = main.StopCleanupForCloseAsync();

        main.Progress.StatusText.Should().Be("Stopping after the current item; remaining items stay marked for a later run…");
        gated.Gate.Set();
        await stop.WaitAsync(TimeSpan.FromSeconds(10));
        await cleanup.WaitAsync(TimeSpan.FromSeconds(10));

        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin");
        main.IsCleaning.Should().BeFalse();
        main.IsCleanupPaused.Should().BeFalse();
        main.Progress.StatusText.Should().StartWith(
            "Cleanup paused: 1 recycled, 0 archived, 0 permanently deleted, 0 skipped, 0 failed; 100 B processed.");
        var remaining = main.Findings.GetFindings().Single(f => f.Path == @"C:\test\root\lib\bin");
        remaining.Status.Should().Be(FindingStatus.Discovered);
        remaining.Decision.Should().Be(CleanupDecision.Recycle);
        main.Findings.ActionableCount.Should().Be(1);
        main.CleanupCommandText.Should().Be("Resume cleanup (1)…");

        await main.StopCleanupForCloseAsync();
    }

    [Fact]
    public async Task Once_closing_begins_no_new_scan_or_cleanup_run_is_accepted()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        var savesBefore = harness.Profiles.SaveCalls;
        var statusBefore = main.Progress.StatusText;
        main.BeginClosing();

        await main.ScanCommand.ExecuteAsync(null);
        await main.CleanupCommand.ExecuteAsync(null);

        main.IsBusy.Should().BeFalse();
        harness.Profiles.SaveCalls.Should().Be(savesBefore, "a refused run returns before its profile save");
        harness.HistoryStore.Runs.Should().BeEmpty("the refused cleanup never reaches its history write");
        harness.Dialogs.CleanupConfirmations.Should().BeEmpty("the refused cleanup never reaches its confirmation");
        main.Progress.StatusText.Should().Be(statusBefore, "a run refused at the guard reports nothing new");
    }

    [Fact]
    public async Task Stop_cleanup_for_close_waits_for_a_pending_run_whose_profile_save_is_held()
    {
        GatedProfileStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapProfileStore = store => gate = new GatedProfileStore(store));
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        gate!.Armed = true;

        // The cleanup is accepted before the close, then stalls inside its profile save. The old close only acted
        // on an IsCleaning run and walked past this one; it now waits for the pending phase to settle too.
        var cleanup = main.CleanupCommand.ExecuteAsync(null);
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the cleanup must be held inside its profile save");

        main.BeginClosing();
        var stop = main.StopCleanupForCloseAsync();
        stop.IsCompleted.Should().BeFalse("the close waits for a pending run to settle, not only an executing one");
        gate.Release.Set();
        await stop.WaitAsync(TimeSpan.FromSeconds(10));
        await cleanup.WaitAsync(TimeSpan.FromSeconds(10));

        main.IsBusy.Should().BeFalse("the reserved guard came back before the window went");
        main.Progress.StatusText.Should().Be("Cleanup not started; the window is closing.");
        harness.Recycle.RecycledPaths.Should().BeEmpty("the run may not start its execution once the close began");
        harness.HistoryStore.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task Stop_cleanup_for_close_gives_up_on_a_pending_run_held_past_its_deadline()
    {
        GatedProfileStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapProfileStore = store => gate = new GatedProfileStore(store));
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        gate!.Armed = true;
        var cleanup = main.CleanupCommand.ExecuteAsync(null);
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the cleanup must be held inside its profile save");

        main.BeginClosing();
        var startedTicks = Environment.TickCount64;
        var stop = main.StopCleanupForCloseAsync();

        // The close waits on the pending phase only up to its deadline: a profile write that never returns may
        // not keep the window alive past that bound, and the late save must not be allowed to start the execution.
        await stop.WaitAsync(TimeSpan.FromMilliseconds(
            (int)CleanupRunCoordinator.PendingCloseDeadline.TotalMilliseconds + 3000));
        (Environment.TickCount64 - startedTicks).Should().BeGreaterThanOrEqualTo(
            (int)CleanupRunCoordinator.PendingCloseDeadline.TotalMilliseconds - 200,
            "the close gives up only when its deadline expires, not before");
        main.Progress.StatusText.Should().Be("Cleanup did not settle before close; abandoning the pending run.");
        main.IsCleaning.Should().BeFalse();
        harness.Recycle.RecycledPaths.Should().BeEmpty();

        gate.Release.Set();
        await cleanup.WaitAsync(TimeSpan.FromSeconds(10));
        main.Progress.StatusText.Should().Be("Cleanup not started; the window is closing.",
            "the late completion reaches the closing guard and never starts the execution");
        harness.HistoryStore.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task The_close_flush_bounds_a_held_session_write_and_reports_the_possible_loss()
    {
        GatedSessionWriteStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapSessionStore = store => gate = new GatedSessionWriteStore(store));
        var main = harness.Main;
        gate!.Armed = true;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Archive;
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the close must have a session write held to bound");

        // The close waits for the queue with a bound: a stalled write may not hold the window open forever, and
        // giving up is reported instead of starting a second writer of the same target.
        var startedTicks = Environment.TickCount64;
        await main.FlushSessionSaveForCloseAsync();
        (Environment.TickCount64 - startedTicks).Should().BeLessThan(
            (int)MainViewModel.CloseFlushTimeout.TotalMilliseconds + 3000,
            "the close gives up on a stalled write within its bound instead of waiting on it");

        harness.Dialogs.Messages.Should().ContainSingle(
            message => message.Title == "Closing" && message.Message.Contains("may not have been saved", StringComparison.Ordinal));
        gate.StartedWrites.Should().Be(1, "the timed-out close must not start a competing writer for the stalled snapshot");

        // Retry behavior preserved: the queue's own writer is untouched, so the newer snapshot still lands.
        gate.Release.Set();
        await main.FlushSessionSaveAsync();
        harness.Sessions.Load("p1")!.Findings.Should().ContainSingle().Which.Decision.Should().Be(CleanupDecision.Archive);
    }

    [Fact]
    public async Task The_close_waits_for_a_profile_save_that_is_still_running()
    {
        GatedProfileStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapProfileStore = store => gate = new GatedProfileStore(store));
        var main = harness.Main;
        await main.PendingProfileSync;
        gate!.Armed = true;

        // The editor's save keeps writing after its click returns, and the window used to be able to go away with
        // that write still running — the profile change lost with nothing left to retry it (pass 17).
        var save = main.ProfileEditor.SaveCurrentAsync();
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the close must have a profile write to wait for");
        var closing = main.WaitPendingPersistenceForCloseAsync();
        closing.IsCompleted.Should().BeFalse("the close waits for the profile write still in flight");

        gate.Release.Set();
        await closing.WaitAsync(TimeSpan.FromSeconds(10));
        await save;
        harness.Dialogs.Messages.Should().BeEmpty("a write that lands inside the bound needs no notice");
    }

    [Fact]
    public async Task The_close_waits_for_the_settings_write_a_closed_dialog_left_running()
    {
        GatedSettingsStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapSettingsStore = store => gate = new GatedSettingsStore(store));
        var main = harness.Main;
        await main.PendingProfileSync;
        gate!.Armed = true;

        harness.Dialogs.OnShowSettings = settings =>
        {
            settings.General.AgeThresholdDaysText = "365";

            // The dialog closes over the write its Save button started; the tab keeps running it on its own.
            _ = settings.General.SaveCommand.ExecuteAsync(null);
            return Task.CompletedTask;
        };

        var open = main.OpenSettingsCommand.ExecuteAsync(null);
        gate.WriteEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the tab's write must be in flight at the close");

        var closing = main.WaitPendingPersistenceForCloseAsync();
        closing.IsCompleted.Should().BeFalse("the settings write the dialog left running belongs to the close wait");

        gate.Release.Set();
        await closing.WaitAsync(TimeSpan.FromSeconds(10));
        await open;
        harness.SettingsStore.Settings.AgeThresholdDays.Should().Be(365);
    }

    [Fact]
    public async Task The_close_wait_bounds_a_profile_save_held_past_its_deadline_and_reports_it()
    {
        GatedProfileStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapProfileStore = store => gate = new GatedProfileStore(store));
        var main = harness.Main;
        await main.PendingProfileSync;
        gate!.Armed = true;
        var save = main.ProfileEditor.SaveCurrentAsync();
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the close must have a stalled write to bound");

        // A write that never returns may not keep the window alive: the close gives up on its own bound and tells
        // the user the last change may not have reached the store instead of hanging there.
        var startedTicks = Environment.TickCount64;
        await main.WaitPendingPersistenceForCloseAsync();
        (Environment.TickCount64 - startedTicks).Should().BeGreaterThanOrEqualTo(
            (int)MainViewModel.CloseFlushTimeout.TotalMilliseconds - 200,
            "the close gives up only when its bound expires, not before");
        harness.Dialogs.Messages.Should().ContainSingle(
            message => message.Title == "Closing" && message.Message.Contains("may not have been saved", StringComparison.Ordinal));

        gate.Release.Set();
        await save;
    }

    [Fact]
    public async Task A_profile_save_that_faulted_does_not_hold_the_close_wait()
    {
        FaultyProfileStore? faulty = null;
        var harness = new MainHarness(configure: h => h.WrapProfileStore = store =>
        {
            faulty = new FaultyProfileStore(store) { ThrowOnSave = true };
            return faulty;
        });
        var main = harness.Main;
        await main.PendingProfileSync;

        var save = main.ProfileEditor.SaveCurrentAsync();
        var closing = main.WaitPendingPersistenceForCloseAsync();

        await closing.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<InvalidOperationException>(() => save);
        harness.Dialogs.Messages.Should().BeEmpty("a write that failed is not a write still running");
        faulty!.ThrowOnSave = false;
        (await main.ProfileEditor.SaveCurrentAsync())!.Name.Should().Be("Work");
    }

    [Fact]
    public async Task Cancel_while_paused_resumes_the_gate_and_cancels_remaining_items()
    {
        GatedMeasureFileSystem? gate = null;
        var harness = new MainHarness(
            wrap: disk => gate = new GatedMeasureFileSystem(disk, @"C:\test\root\app\bin"),
            configure: h =>
            {
                h.Disk.AddFile(@"C:\test\root\lib\Lib.csproj", 10);
                h.Disk.AddFile(@"C:\test\root\lib\bin\y.dll", 50);
            });
        using var gated = gate!;
        var main = harness.Main;
        await RunHeadlessAsync(() => main.ScanCommand.ExecuteAsync(null));
        main.Findings.VisibleFindings.Should().HaveCount(2);
        foreach (var row in main.Findings.VisibleFindings.ToList())
        {
            row.Decision = CleanupDecision.Recycle;
        }

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        gated.Armed = true;

        var cleanup = Task.Run(() => main.CleanupCommand.ExecuteAsync(null));
        gated.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        main.ToggleCleanupPauseCommand.Execute(null);
        gated.Gate.Set();
        await WaitUntilAsync(() => main.Progress.Value >= 1);

        main.CancelOperationCommand.Execute(null);

        await cleanup.WaitAsync(TimeSpan.FromSeconds(10));

        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin");
        main.IsCleaning.Should().BeFalse();
        main.IsCleanupPaused.Should().BeFalse();
        main.PauseCleanupText.Should().Be("Pause");
        main.Progress.StatusText.Should().StartWith(
            "Cleanup complete: 1 recycled, 0 archived, 0 permanently deleted, 0 skipped, 0 failed, 1 cancelled;");

        var recycled = main.Findings.GetFindings().Single(f => f.Path == @"C:\test\root\app\bin");
        recycled.Status.Should().Be(FindingStatus.Recycled);
        var remaining = main.Findings.GetFindings().Single(f => f.Path == @"C:\test\root\lib\bin");
        remaining.Status.Should().Be(FindingStatus.Discovered);
        remaining.Decision.Should().Be(CleanupDecision.Recycle);
        remaining.FailureReason.Should().BeNull();
        main.Findings.ActionableCount.Should().Be(1);
        main.CleanupCommandText.Should().Be("Clean up marked (1)…");
        main.Findings.Overview.MarkedCountText.Should().Be("1");

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        await RunHeadlessAsync(() => main.CleanupCommand.ExecuteAsync(null));

        harness.Recycle.RecycledPaths.Should().Equal(@"C:\test\root\app\bin", @"C:\test\root\lib\bin");
        main.Progress.StatusText.Should().StartWith("Cleanup complete: 1 recycled,");
        main.Findings.GetFindings().Single(f => f.Path == @"C:\test\root\lib\bin").Status.Should().Be(FindingStatus.Recycled);
        main.Findings.ActionableCount.Should().Be(0);
        main.CleanupCommandText.Should().Be("Clean up marked…");
    }

    [Fact]
    public async Task Cancel_during_a_recycle_keeps_the_cancellation_message_while_the_item_finishes()
    {
        GatedMeasureFileSystem? gate = null;
        MainViewModel? main = null;
        string? statusAfterLateProgress = null;
        using var inRecycle = new ManualResetEventSlim(false);
        using var releaseRecycle = new ManualResetEventSlim(false);
        var harness = new MainHarness(
            wrap: disk => gate = new GatedMeasureFileSystem(disk, @"C:\test\root\app\bin"),
            configure: h => h.Recycle.OnRecycle = progress =>
            {
                inRecycle.Set();
                releaseRecycle.Wait(TimeSpan.FromSeconds(10));
                progress?.Report(new RecycleProgress(5, 7));
                statusAfterLateProgress = main!.Progress.StatusText;
            });
        using var gated = gate!;
        main = harness.Main;
        await RunHeadlessAsync(() => main.ScanCommand.ExecuteAsync(null));
        foreach (var row in main.Findings.VisibleFindings.ToList())
        {
            row.Decision = CleanupDecision.Recycle;
        }

        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);
        gated.Armed = true;
        var cleanup = Task.Run(() => main.CleanupCommand.ExecuteAsync(null));
        gated.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        gated.Gate.Set();
        inRecycle.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        main.CancelOperationCommand.Execute(null);
        main.Progress.StatusText.Should().Be("Cancellation requested; finishing the current item…");

        releaseRecycle.Set();
        await cleanup.WaitAsync(TimeSpan.FromSeconds(10));

        statusAfterLateProgress.Should().Be("Cancellation requested; finishing the current item…");
        main.Progress.StatusText.Should().StartWith(
            "Cleanup complete: 1 recycled, 0 archived, 0 permanently deleted, 0 skipped, 0 failed, 0 cancelled;");
    }

    [Fact]
    public async Task Scan_runs_off_the_calling_thread_so_the_caller_returns_while_scanning()
    {
        GatedFileSystem? gate = null;
        var harness = new MainHarness(wrap: disk => gate = new GatedFileSystem(disk, @"C:\test\root"));
        using var gated = gate!;
        var main = harness.Main;

        var callerReturned = new ManualResetEventSlim(false);
        Task? scanTask = null;
        var caller = new Thread(() =>
        {
            scanTask = main.ScanCommand.ExecuteAsync(null);
            callerReturned.Set();
        });
        caller.Start();

        var returnedWhileScanning = callerReturned.Wait(TimeSpan.FromSeconds(5));
        gated.Gate.Set();
        caller.Join(TimeSpan.FromSeconds(5)).Should().BeTrue();
        await scanTask!;

        returnedWhileScanning.Should().BeTrue();
        main.Findings.TotalCount.Should().Be(1);
        main.Progress.StatusText.Should().Be(
            "Scan complete in 0.0 s: 1 findings, 1 with a Recycle Bin or Archive suggestion. Review each finding before deciding.");
        main.IsScanning.Should().BeFalse();
    }

    [Fact]
    public async Task OpenSettings_reloads_settings_rules_and_refreshes_stale_visibility()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        var finding = new Finding
        {
            Path = @"C:\test\root\app\bin",
            RootPath = @"C:\test\root",
            ProjectPath = @"C:\test\root\app",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsConfirmed = true,
            MarkerMatched = "*.csproj",
            SizeBytes = 100,
            FileCount = 1,
            LastWriteUtc = DateTime.UtcNow.AddDays(-60),
            IsFullyAnalyzed = true,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Keep,
            Status = FindingStatus.Discovered,
        };
        main.Findings.SetFindings([finding]);
        main.Findings.Filter.AgeFilter = FindingsFilter.StaleAge;
        main.Findings.VisibleFindings.Should().ContainSingle();
        main.EffectiveAgeThresholdDays.Should().Be(30);

        harness.Dialogs.OnShowSettings = async settings =>
        {
            settings.Templates.Templates.Should().HaveCount(3);
            settings.CustomRules.Rules.Should().ContainSingle();
            settings.General.AgeThresholdDaysText.Should().Be("30");
            harness.Rules.UserTemplates.Add(new CleanupTemplate
            {
                Id = "user-b",
                Name = "Extra cache",
                CandidateDirectoryNames = ["cache"],
                MarkerPatterns = ["custom.marker"],
            });
            harness.Rules.CustomRules.Add(new CustomRule
            {
                Id = "rule-2",
                Name = "Rule 2",
                DirectoryName = "temp",
            });
            settings.General.AgeThresholdDaysText = "365";
            await settings.General.SaveCommand.ExecuteAsync(null);
        };

        await main.OpenSettingsCommand.ExecuteAsync(null);

        harness.Dialogs.SettingsWindows.Should().ContainSingle();
        harness.SettingsStore.SaveCalls.Should().Be(1);
        harness.SettingsStore.Settings.AgeThresholdDays.Should().Be(365);
        main.EffectiveAgeThresholdDays.Should().Be(365);
        main.Findings.VisibleFindings.Should().BeEmpty();
        main.Findings.TotalCount.Should().Be(1);
        main.ProfileEditor.Fields.CustomRuleToggles.Select(toggle => toggle.RuleId).Should().Equal("rule-1", "rule-2");
        main.ProfileEditor.Fields.Roots[0].Templates.Select(toggle => toggle.TemplateId).Should()
            .Equal("user-b", "user-a");
        main.ProfileEditor.Fields.Roots[0].EnabledTemplateIds.Should().BeEmpty();
        main.Progress.StatusText.Should().Be("Settings reloaded.");
    }

    [Fact]
    public async Task OpenSettings_persists_hidden_built_in_templates_without_listing_them_for_roots()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        main.ProfileEditor.Fields.Roots[0].Templates.Select(toggle => toggle.TemplateId).Should().Equal("user-a");

        harness.Dialogs.OnShowSettings = async settings =>
        {
            settings.Visibility.Templates.Single(item => item.TemplateId == "javascript-typescript").IsVisible = false;
            await settings.Visibility.SaveCommand.ExecuteAsync(null);
        };

        await main.OpenSettingsCommand.ExecuteAsync(null);

        harness.SettingsStore.Settings.HiddenBuiltInTemplateIds.Should().Equal("javascript-typescript");
        main.ProfileEditor.Fields.Roots[0].Templates.Select(toggle => toggle.TemplateId).Should().Equal("user-a");

        harness.Dialogs.OnShowSettings = async settings =>
        {
            settings.Visibility.ShowAllCommand.Execute(null);
            await settings.Visibility.SaveCommand.ExecuteAsync(null);
        };

        await main.OpenSettingsCommand.ExecuteAsync(null);

        harness.SettingsStore.Settings.HiddenBuiltInTemplateIds.Should().BeEmpty();
        main.ProfileEditor.Fields.Roots[0].Templates.Select(toggle => toggle.TemplateId).Should().Equal("user-a");
    }

    [Fact]
    public async Task OpenSettings_waits_for_a_tab_save_that_is_still_running_when_the_dialog_closes()
    {
        GatedSettingsStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapSettingsStore = store => gate = new GatedSettingsStore(store));
        var main = harness.Main;
        await main.PendingProfileSync;
        gate!.Armed = true;

        harness.Dialogs.OnShowSettings = settings =>
        {
            settings.General.AgeThresholdDaysText = "365";

            // The dialog closes over the write its Save button started; the tab keeps running it on its own.
            _ = settings.General.SaveCommand.ExecuteAsync(null);
            return Task.CompletedTask;
        };

        var open = main.OpenSettingsCommand.ExecuteAsync(null);
        gate.WriteEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the tab's write must be in flight at the close");

        // Unfixed, the reload after the dialog runs to completion over that held write; fixed, it joins the tab's
        // pending save first, so the reload cannot report while the write is still running.
        var reloadedOverThePendingWrite = await ConditionAppearsAsync(
            () => main.Progress.StatusText == "Settings reloaded.",
            TimeSpan.FromSeconds(2));
        gate.Release.Set();
        await open;

        reloadedOverThePendingWrite.Should().BeFalse("the reload may not finish before the write it is meant to pick up");
        harness.SettingsStore.Settings.AgeThresholdDays.Should().Be(365);
        main.EffectiveAgeThresholdDays.Should().Be(365, "the record the dialog wrote is the one the app uses after it closes");
    }

    [Fact]
    public async Task OpenSettings_waits_for_an_editor_write_that_is_still_running_when_the_dialog_closes()
    {
        GatedRuleStore? gate = null;
        var harness = new MainHarness(configure: h => h.WrapRuleStore = store => gate = new GatedRuleStore(store) { ArmSaves = true });
        var main = harness.Main;
        await main.PendingProfileSync;
        SettingsViewModel? shown = null;

        harness.Dialogs.OnShowSettings = settings =>
        {
            shown = settings;
            // The custom-rule editor's Save keeps running on its own after the dialog window goes away.
            _ = settings.CustomRules.SaveRuleCommand.ExecuteAsync(null);
            return Task.CompletedTask;
        };

        var open = main.OpenSettingsCommand.ExecuteAsync(null);
        gate!.SaveEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the editor's write must be in flight at the close");

        // Unfixed, PendingPersistence covered only the two settings tabs, so the reload read the record while the
        // editor's write was still running; fixed, it joins the editors' chains too.
        var reloadedOverThePendingWrite = await ConditionAppearsAsync(
            () => main.Progress.StatusText == "Settings reloaded.",
            TimeSpan.FromSeconds(2));
        gate.SaveRelease.Set();
        await open;

        reloadedOverThePendingWrite.Should().BeFalse("the reload may not finish before the editor write it is meant to pick up");
        shown!.CustomRules.StatusMessage.Should().StartWith("Saved custom rule '", "the held editor save landed once released");
        main.Progress.StatusText.Should().Be("Settings reloaded.", "the reload runs after the editor chain it now joins");
    }

    [Fact]
    public async Task Scan_persists_discovery_session_and_a_new_instance_restores_findings_and_decisions()
    {
        var harness = new MainHarness();
        await harness.Main.ScanCommand.ExecuteAsync(null);
        harness.Main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        await harness.FlushAsync();

        harness.Sessions.Load("p1").Should().NotBeNull();
        var saved = harness.Sessions.Load("p1")!;
        saved.SavedUtc.Should().Be(harness.Clock.UtcNow);
        saved.Findings.Should().ContainSingle().Which.Decision.Should().Be(CleanupDecision.Recycle);

        var reopened = harness.CreateMain();

        var row = reopened.Findings.VisibleFindings.Should().ContainSingle().Subject;
        row.Path.Should().Be(@"C:\test\root\app\bin");
        row.Finding.Decision.Should().Be(CleanupDecision.Recycle);
        row.Finding.Status.Should().Be(FindingStatus.Discovered);
        row.SizeText.Should().Be("100 B");
        reopened.Progress.StatusText.Should().StartWith("Restored discovery session from ");
        reopened.Progress.StatusText.Should().EndWith("1 findings, 1 eligible. Run Scan to refresh.");
    }

    [Fact]
    public async Task The_flush_leaves_the_latest_decision_in_the_store_for_a_reopened_window()
    {
        var harness = new MainHarness();
        await harness.Main.ScanCommand.ExecuteAsync(null);
        harness.Main.Findings.VisibleFindings[0].Decision = CleanupDecision.Archive;
        harness.Main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;

        await harness.FlushAsync();

        harness.Sessions.Load("p1")!.Findings.Should().ContainSingle().Which.Decision.Should().Be(CleanupDecision.Recycle);
        var reopened = harness.CreateMain();
        reopened.Findings.VisibleFindings.Should().ContainSingle().Which.Finding.Decision.Should().Be(CleanupDecision.Recycle);
    }

    [Fact]
    public async Task The_view_model_close_chain_flushes_the_pending_session_to_the_store()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Archive;

        await main.FlushSessionSaveAsync();

        harness.Sessions.Load("p1")!.Findings.Should().ContainSingle().Which.Decision.Should().Be(CleanupDecision.Archive);
    }

    [Fact]
    public async Task Switching_profiles_while_a_session_loads_never_writes_the_previous_profiles_findings_into_it()
    {
        GatedSessionLoadStore? gate = null;
        var harness = new MainHarness(configure: h =>
        {
            h.Profiles.SaveProfile(new Profile
            {
                Id = "p2",
                Name = "Personal",
                Roots = [new RootConfiguration { Path = @"C:\test\personal", EnabledTemplateIds = ["dotnet"] }],
            });
            h.Sessions.Save(new ScanSession
            {
                ProfileId = "p2",
                SavedUtc = h.Clock.UtcNow,
                Elapsed = TimeSpan.FromSeconds(7),
                Findings = [PersonalFinding()],
            });
            h.WrapSessionStore = store => gate = new GatedSessionLoadStore(store);
        });
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);

        gate!.Armed = true;
        main.ProfileEditor.SelectedProfile = main.ProfileEditor.Profiles.Single(profile => profile.Id == "p2");
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        main.ProfileEditor.SelectedProfile!.Id.Should().Be("p2");
        main.Findings.VisibleFindings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\root\app\bin");

        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        await harness.FlushAsync();

        harness.Sessions.Load("p2")!.Findings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\personal\bin");

        gate.Release.Set();
        await main.PendingProfileSync;

        main.Findings.VisibleFindings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\personal\bin");
        harness.Sessions.Load("p2")!.Findings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\personal\bin");
    }

    private static Finding PersonalFinding() => new()
    {
        Path = @"C:\test\personal\bin",
        RootPath = @"C:\test\personal",
        ProjectPath = @"C:\test\personal\app",
        TemplateId = "dotnet",
        TemplateName = ".NET / C#",
        IsConfirmed = true,
        MarkerMatched = "*.csproj",
        SizeBytes = 200,
        FileCount = 2,
        LastWriteUtc = DateTime.UtcNow.AddDays(-60),
        IsFullyAnalyzed = true,
        SuggestedDecision = CleanupDecision.Recycle,
        Decision = CleanupDecision.Keep,
        Status = FindingStatus.Discovered,
    };

    [Fact]
    public void Restore_shows_the_scan_duration_saved_with_the_session()
    {
        var savedUtc = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var harness = new MainHarness(configure: h => h.Sessions.Save(new ScanSession
        {
            ProfileId = "p1",
            SavedUtc = savedUtc,
            Elapsed = TimeSpan.FromSeconds(42),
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
                    SizeBytes = 100,
                    FileCount = 1,
                    LastWriteUtc = DateTime.UtcNow.AddDays(-60),
                    IsFullyAnalyzed = true,
                    SuggestedDecision = CleanupDecision.Recycle,
                    Decision = CleanupDecision.Keep,
                    Status = FindingStatus.Discovered,
                },
            ],
        }));

        var main = harness.Main;

        main.Progress.StatusText.Should().Be(
            $"Restored discovery session from {savedUtc.ToLocalTime():g} (scan took 42.0 s): "
            + "1 findings, 1 eligible. Run Scan to refresh.");
    }

    [Fact]
    public async Task Scan_clears_the_previous_saved_session_before_discovering_again()
    {
        var harness = new MainHarness();
        await harness.Main.ScanCommand.ExecuteAsync(null);
        harness.Main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Sessions.DeletedProfileIds.Should().Equal("p1");

        await harness.Main.ScanCommand.ExecuteAsync(null);

        await harness.FlushAsync();
        harness.Sessions.DeletedProfileIds.Should().Equal("p1", "p1");
        harness.Sessions.Load("p1").Should().NotBeNull();
        var saved = harness.Sessions.Load("p1")!;
        saved.Findings.Should().ContainSingle().Which.Decision.Should().Be(CleanupDecision.Keep);
    }

    [Fact]
    public async Task Cleanup_updates_the_saved_session_and_reopening_shows_resulting_status()
    {
        var harness = new MainHarness();
        await harness.Main.ScanCommand.ExecuteAsync(null);
        harness.Main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(true, false);

        await harness.Main.CleanupCommand.ExecuteAsync(null);

        await harness.FlushAsync();
        harness.Sessions.Load("p1")!.Findings.Should().ContainSingle().Which.Status.Should().Be(FindingStatus.Recycled);
        var reopened = harness.CreateMain();
        reopened.Findings.GetFindings().Should().ContainSingle().Which.Status.Should().Be(FindingStatus.Recycled);
    }

    [Fact]
    public async Task Switching_profiles_restores_each_profiles_own_session()
    {
        var harness = new MainHarness(configure: h =>
        {
            h.Profiles.SaveProfile(new Profile
            {
                Id = "p2",
                Name = "Two",
                Roots = [new RootConfiguration { Path = @"C:\test\other", EnabledTemplateIds = ["dotnet"] }],
            });
        });
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);
        main.Findings.TotalCount.Should().Be(1);

        main.ProfileEditor.SelectedProfile = main.ProfileEditor.Profiles[1];
        await main.PendingProfileSync;

        main.Findings.TotalCount.Should().Be(0);
        main.Progress.StatusText.Should().Be("Switched to profile 'Two'. No saved discovery session; run Scan to discover candidates.");

        main.ProfileEditor.SelectedProfile = main.ProfileEditor.Profiles[0];
        await main.PendingProfileSync;

        main.Findings.TotalCount.Should().Be(1);
        main.Progress.StatusText.Should().StartWith("Restored discovery session from ");
    }

    [Fact]
    public async Task A_profile_switch_the_user_undid_before_its_write_returns_does_not_apply()
    {
        GatedProfileStore? gate = null;
        var harness = new MainHarness(configure: h =>
        {
            h.WrapProfileStore = store => gate = new GatedProfileStore(store);
            h.Profiles.SaveProfile(new Profile
            {
                Id = "p2",
                Name = "Two",
                Roots = [new RootConfiguration { Path = @"C:\test\other", EnabledTemplateIds = ["dotnet"] }],
            });
        });
        var main = harness.Main;
        await main.PendingProfileSync;
        gate!.Armed = true;

        // The switch to Two is held inside the persist of the outgoing profile; the user picks Work again before
        // that write returns, so the queued switch is already stale when it resumes.
        main.ProfileEditor.SelectedProfile = main.ProfileEditor.Profiles[1];
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        var staleSwitch = main.PendingProfileSync;
        main.ProfileEditor.SelectedProfile = main.ProfileEditor.Profiles[0];

        gate.Release.Set();
        await Task.WhenAll(staleSwitch, main.PendingProfileSync);

        main.ProfileEditor.SelectedProfile!.Id.Should().Be("p1");
        main.ProfileEditor.Fields.ProfileName.Should().Be("Work",
            "a switch the user undid may not leave the other profile's fields on screen");
        harness.SettingsStore.Settings.ActiveProfileId.Should().Be("p1",
            "a switch the user undid may not persist the other profile as the active one");
    }

    [Fact]
    public async Task Broad_root_scan_reports_root_warning()
    {
        var harness = new MainHarness(configure: h => h.Profiles.SaveProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots = [new RootConfiguration { Path = @"C:\", EnabledTemplateIds = ["dotnet"] }],
        }));
        var main = harness.Main;

        await main.ScanCommand.ExecuteAsync(null);

        var warning = main.Warnings.RootWarnings.Should().ContainSingle().Subject;
        warning.RootPath.Should().Be(@"C:\");
        warning.Message.Should().Be(
            @"Root 'C:\' is an entire drive; scanning it may take a long time and surface unrelated matches. "
            + @"Root 'C:\' is the user profile or contains it; it mixes many unrelated folders.");
        main.Warnings.ScanWarnings.Should().BeEmpty();
        main.Findings.TotalCount.Should().Be(1);
        main.Progress.StatusText.Should().Be(
            "Scan complete in 0.0 s: 1 findings, 1 with a Recycle Bin or Archive suggestion. Review each finding before deciding.");
    }

    [Fact]
    public async Task Active_profile_initialization_saves_when_active_id_mismatch_and_switching_profiles_persists()
    {
        var harness = new MainHarness(configure: h =>
        {
            h.Profiles.Profiles.Clear();
            h.Profiles.SaveProfile(new Profile
            {
                Id = "p1",
                Name = "One",
                Roots = [new RootConfiguration { Path = @"C:\test\one", EnabledTemplateIds = ["dotnet"] }],
            });
            h.Profiles.SaveProfile(new Profile
            {
                Id = "p2",
                Name = "Two",
                Roots = [new RootConfiguration { Path = @"C:\test\two", EnabledTemplateIds = ["dotnet"] }],
            });
            h.SettingsStore.Settings = new UserSettings
            {
                AgeThresholdDays = 30,
                ActiveProfileId = "other",
                HistoryRetentionRuns = 50,
            };
        });
        var main = harness.Main;

        // The sync test-harness Initialize cannot await the activation write, so settle it before asserting.
        await main.PendingProfileSync;

        harness.SettingsStore.SaveCalls.Should().Be(1);
        harness.SettingsStore.Settings.ActiveProfileId.Should().Be("p1");
        main.ProfileEditor.SelectedProfile!.Id.Should().Be("p1");
        main.ProfileEditor.Fields.ProfileName.Should().Be("One");
        harness.Profiles.SaveCalls.Should().Be(3);

        main.ProfileEditor.Fields.ProfileName = "One edited";
        main.ProfileEditor.SelectedProfile = main.ProfileEditor.Profiles[1];
        await main.PendingProfileSync;

        harness.Profiles.SaveCalls.Should().Be(4);
        harness.Profiles.SavedProfiles[3].Id.Should().Be("p1");
        harness.Profiles.SavedProfiles[3].Name.Should().Be("One edited");
        main.ProfileEditor.Fields.ProfileName.Should().Be("Two");
        harness.SettingsStore.SaveCalls.Should().Be(2);
        harness.SettingsStore.Settings.ActiveProfileId.Should().Be("p2");
    }

    [Fact]
    public async Task Scan_without_roots_reports_status_without_starting_scan()
    {
        var harness = new MainHarness(configure: h =>
        {
            h.Profiles.Profiles.Clear();
            h.Profiles.SaveProfile(new Profile { Id = "p1", Name = "Empty" });
            h.SettingsStore.Settings = new UserSettings
            {
                AgeThresholdDays = 30,
                ActiveProfileId = "p1",
                HistoryRetentionRuns = 50,
            };
        });
        var main = harness.Main;

        await main.ScanCommand.ExecuteAsync(null);

        main.Progress.StatusText.Should().Be("Add at least one root folder to the profile before scanning.");
        main.IsScanning.Should().BeFalse();
        main.Findings.TotalCount.Should().Be(0);
        harness.SettingsStore.SaveCalls.Should().Be(0);
        harness.Profiles.SaveCalls.Should().Be(3);
    }

    [Fact]
    public async Task Cleanup_without_actions_reports_status_and_declined_confirmation_makes_no_change()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        await main.ScanCommand.ExecuteAsync(null);

        await main.CleanupCommand.ExecuteAsync(null);

        main.Progress.StatusText.Should().Be(
            "Nothing is marked for cleanup. Mark findings as Move to Archive, Recycle Bin or Delete permanently first.");
        harness.Dialogs.CleanupConfirmations.Should().BeEmpty();

        main.Findings.VisibleFindings[0].Decision = CleanupDecision.Recycle;
        harness.Dialogs.CleanupResult = new CleanupConfirmationResult(false, false);

        await main.CleanupCommand.ExecuteAsync(null);

        harness.Dialogs.CleanupConfirmations.Should().ContainSingle();
        main.Progress.StatusText.Should().Be("Cleanup cancelled before any change was made.");
        harness.Recycle.RecycledPaths.Should().BeEmpty();
        harness.HistoryStore.Runs.Should().BeEmpty();
        var row = main.Findings.VisibleFindings.Should().ContainSingle().Subject;
        row.Finding.Status.Should().Be(FindingStatus.Discovered);
        row.Finding.Decision.Should().Be(CleanupDecision.Recycle);
        main.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task Construction_with_existing_history_loads_selected_run_entries()
    {
        var started = new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc);
        var harness = new MainHarness(configure: h => h.HistoryStore.AppendRun(
            new CleanupRunRecord
            {
                Id = "run-existing",
                StartedUtc = started,
                CompletedUtc = started.AddMinutes(1),
                ProfileName = "Work",
                Entries =
                [
                    new HistoryEntry
                    {
                        TimestampUtc = started,
                        RootPath = @"C:\test\root",
                        CandidatePath = @"C:\test\root\app\bin",
                        SourceName = ".NET / C#",
                        Decision = CleanupDecision.Recycle,
                        Outcome = ActionOutcome.Recycled,
                        SizeBytes = 100,
                        FileCount = 1,
                    },
                ],
            },
            50));

        var main = harness.Main;

        // Startup selects the run synchronously but loads its entries off the calling thread, so settle it here.
        await main.History.PendingSelectionLoad;

        var run = main.History.Runs.Should().ContainSingle().Subject;
        run.Run.Id.Should().Be("run-existing");
        main.History.SelectedRun.Should().BeSameAs(run);
        var entry = main.History.SelectedEntries.Should().ContainSingle().Subject;
        entry.OutcomeText.Should().Be("Recycled");
        entry.DecisionText.Should().Be("Recycle Bin");
        entry.SizeText.Should().Be("100 B");
        entry.FileCountText.Should().Be("1");
    }

    [Fact]
    public async Task Charts_view_choice_loads_from_settings_and_toggling_persists_it()
    {
        var harness = new MainHarness(configure: h => h.SettingsStore.Settings = new UserSettings
        {
            AgeThresholdDays = 30,
            ActiveProfileId = "p1",
            HistoryRetentionRuns = 50,
            ShowFindingsCharts = false,
        });
        var main = harness.Main;

        main.Findings.ShowCharts.Should().BeFalse();
        harness.SettingsStore.SaveCalls.Should().Be(0);

        main.Findings.ShowCharts = true;
        await main.PendingProfileSync;

        harness.SettingsStore.SaveCalls.Should().Be(1);
        harness.SettingsStore.Settings.ShowFindingsCharts.Should().BeTrue();
        harness.SettingsStore.Settings.AgeThresholdDays.Should().Be(30);
    }

    [Fact]
    public async Task Reviewing_a_decision_from_the_chart_never_changes_the_saved_chart_view_preference()
    {
        var harness = new MainHarness();
        var main = harness.Main;
        main.Findings.ShowCharts.Should().BeTrue();
        harness.SettingsStore.SaveCalls.Should().Be(0);

        main.Findings.ReviewDecisionCommand.Execute("Keep");

        main.Findings.ShowCharts.Should().BeFalse();
        main.Findings.Filter.DecisionFilter.Should().Be("Keep");
        harness.SettingsStore.SaveCalls.Should().Be(0);
        harness.SettingsStore.Settings.ShowFindingsCharts.Should().BeTrue();

        main.Findings.ShowCharts = true;
        await main.PendingProfileSync;

        main.Findings.ShowCharts.Should().BeTrue();
        main.Findings.Filter.DecisionFilter.Should().Be(FindingsFilter.AllDecisions);
        harness.SettingsStore.SaveCalls.Should().Be(0);
        harness.SettingsStore.Settings.ShowFindingsCharts.Should().BeTrue();

        main.Findings.ShowTableView = true;
        await main.PendingProfileSync;

        harness.SettingsStore.SaveCalls.Should().Be(1);
        harness.SettingsStore.Settings.ShowFindingsCharts.Should().BeFalse();
    }

    [Fact]
    public void Show_about_command_opens_the_about_dialog()
    {
        var harness = new MainHarness();

        harness.Main.ShowAboutCommand.Execute(null);

        harness.Dialogs.AboutShownCount.Should().Be(1);
    }

    [Fact]
    public void Open_documentation_command_opens_the_documentation_site()
    {
        var harness = new MainHarness();

        harness.Main.OpenDocumentationCommand.Execute(null);

        harness.Shell.OpenedUrls.Should().Equal(AppInfo.DocumentationUrl);
    }

    [Fact]
    public void Open_documentation_command_reports_a_link_that_cannot_be_opened()
    {
        var harness = new MainHarness();
        harness.Shell.FailureMessage = "boom";

        harness.Main.OpenDocumentationCommand.Execute(null);

        harness.Main.Progress.StatusText.Should().Be("Could not open documentation: boom");
        harness.Shell.OpenedUrls.Should().BeEmpty();
    }

    private sealed class MainHarness
    {
        public MainHarness(
            Func<FakeFileSystem, IFileSystemEnumerator>? wrap = null,
            Action<MainHarness>? configure = null)
        {
            Disk.AddFile(@"C:\test\root\app\App.csproj", 10);
            Disk.AddFile(@"C:\test\root\app\bin\x.dll", 100);
            FileSystem = wrap?.Invoke(Disk) ?? Disk;
            SettingsStore.Settings = new UserSettings
            {
                AgeThresholdDays = 30,
                ActiveProfileId = "p1",
                HistoryRetentionRuns = 50,
            };
            Profiles.SaveProfile(new Profile
            {
                Id = "p1",
                Name = "Work",
                Roots = [new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = ["dotnet"] }],
            });
            configure?.Invoke(this);

            Main = CreateMain();
        }

        public MainViewModel CreateMain(bool initialize = true)
        {
            var settingsHandler = new SettingsHandler(WrapSettingsStore?.Invoke(SettingsStore) ?? SettingsStore);
            var profileHandler = new ProfileHandler(WrapProfileStore?.Invoke(Profiles) ?? Profiles, Sessions);
            var ruleAuthoring = new RuleAuthoringHandler(WrapRuleStore?.Invoke(Rules) ?? Rules);
            var scanWorkflow = new ScanWorkflowHandler(
                Rules,
                FileSystem,
                new BroadRootAnalyzer(FileSystem, Environment),
                new ScanEngine(FileSystem, NullLogger<ScanWorkflowHandler>.Instance),
                Clock,
                NullLogger<ScanWorkflowHandler>.Instance);
            var cleanupHandler = new CleanupHandler(
                FileSystem,
                Recycle,
                Permanent,
                Archive,
                HistoryStore,
                new ArchiveHandler(Environment),
                Clock,
                NullLogger<CleanupHandler>.Instance);
            var historyHandler = new HistoryHandler(HistoryStore, Exporter);
            var decideHandler = new DecideHandler(Profiles);
            var investigateHandler = new InvestigateHandler(FileSystem, Shell, Rules);
            var sessionHandler = new ScanSessionHandler(WrapSessionStore?.Invoke(Sessions) ?? Sessions, Clock);
            var saveQueue = new SessionSaveQueue(sessionHandler, NullLogger.Instance);
            SaveQueue = saveQueue;
            var main = App.CreateMainViewModel(
                settingsHandler,
                scanWorkflow,
                cleanupHandler,
                historyHandler,
                decideHandler,
                investigateHandler,
                profileHandler,
                ruleAuthoring,
                sessionHandler,
                saveQueue,
                Update,
                Shell,
                Dialogs,
                NullLogger<MainViewModel>.Instance);
            if (initialize)
            {
                main.Initialize();
            }

            return main;
        }

        /// <summary>The queue the most recently created main view model writes its sessions through.</summary>
        public SessionSaveQueue SaveQueue { get; private set; } = null!;

        /// <summary>
        /// Wraps the profile store the view model persists through; a test uses it to hold a profile save
        /// off-thread and observe what the run guards do while that save is in flight.
        /// </summary>
        public Func<IProfileStore, IProfileStore>? WrapProfileStore { get; set; }

        /// <summary>
        /// Wraps the rule store the template and custom-rule editors persist through; a test uses it to hold an
        /// editor write in flight and observe what the settings reload does before that write has landed.
        /// </summary>
        public Func<IRuleStore, IRuleStore>? WrapRuleStore { get; set; }

        /// <summary>
        /// Wraps the settings store the view model writes through; a test uses it to hold a settings write in
        /// flight and observe what the caller does before that write has landed.
        /// </summary>
        public Func<ISettingsStore, ISettingsStore>? WrapSettingsStore { get; set; }

        /// <summary>
        /// Wraps the session store the view model restores through; a test uses it to hold a session read in
        /// flight and observe what a profile switch does while that read has not been applied yet.
        /// </summary>
        public Func<IScanSessionStore, IScanSessionStore>? WrapSessionStore { get; set; }

        /// <summary>Waits until every scheduled session write of the current queue has reached the store.</summary>
        public Task FlushAsync() => SaveQueue.FlushAsync();

        public InMemoryRuleStore Rules { get; } = InMemoryRuleStore.WithDotnetAndRules();

        public InMemoryProfileStore Profiles { get; } = new();

        public InMemorySettingsStore SettingsStore { get; } = new();

        public InMemoryHistoryStore HistoryStore { get; } = new();

        public InMemoryScanSessionStore Sessions { get; } = new();

        public FakeFileSystem Disk { get; } = new();

        public IFileSystemEnumerator FileSystem { get; }

        public FakeEnvironment Environment { get; } = new();

        public FakeClock Clock { get; } = new();

        public FakeShellService Shell { get; } = new();

        public FakeRecycleBin Recycle { get; } = new();

        public FakePermanentDeletion Permanent { get; } = new();

        public FakeArchiveService Archive { get; } = new();

        public FakeReportExporter Exporter { get; } = new();

        public FakeDialogService Dialogs { get; } = new();

        public FakeUpdateService Update { get; } = new();

        public MainViewModel Main { get; }
    }

    private sealed class ExplodingFileSystem : IFileSystemEnumerator
    {
        private readonly string _rootPath;
        private readonly string _message;

        public ExplodingFileSystem(string rootPath, string message)
        {
            _rootPath = rootPath;
            _message = message;
        }

        public bool DirectoryExists(string path) => PathText.EqualsPath(path, _rootPath);

        public bool FileExists(string path) => throw new InvalidOperationException(_message);

        public DirectoryListing ListDirectory(string path) => throw new InvalidOperationException(_message);

        public DateTime? GetDirectoryLastWriteTimeUtc(string path) => throw new InvalidOperationException(_message);

        public string? ReadTextFile(string path, int maxLength) => throw new InvalidOperationException(_message);

        public DirectoryMeasure MeasureDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken,
            IReadOnlySet<string>? excludedDirectories = null)
        {
            return new DirectoryMeasure();
        }

        public DirectoryMeasure VerifyDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken)
        {
            return new DirectoryMeasure();
        }

        public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
        {
            return [];
        }
    }

    /// <summary>
    /// Holds the first armed session read short of the store so a test can observe the profile-switch window between
    /// the picker moving and the loaded session being applied (refactors/05: a decision raised in that window belongs
    /// to the findings on screen, not to the profile whose read is still in flight).
    /// </summary>
    private sealed class GatedSessionLoadStore : IScanSessionStore
    {
        private readonly IScanSessionStore _inner;
        private int _held;

        public GatedSessionLoadStore(IScanSessionStore inner)
        {
            _inner = inner;
        }

        public bool Armed { get; set; }

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        public ScanSession? Load(string profileId)
        {
            if (Armed && Interlocked.Exchange(ref _held, 1) == 0)
            {
                Entered.Set();
                Release.Wait(TimeSpan.FromSeconds(10));
            }

            return _inner.Load(profileId);
        }

        public void Save(ScanSession session) => _inner.Save(session);

        public void Delete(string profileId) => _inner.Delete(profileId);
    }

    /// <summary>
    /// Holds the first armed session write inside the store so a test can observe what the close sequence does
    /// while a snapshot cannot land (refactors/05 pass 16: the close flush is bounded and must not start a second
    /// writer of the stalled profile's file).
    /// </summary>
    private sealed class GatedSessionWriteStore : IScanSessionStore
    {
        private readonly IScanSessionStore _inner;
        private int _held;

        public GatedSessionWriteStore(IScanSessionStore inner)
        {
            _inner = inner;
        }

        public bool Armed { get; set; }

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        /// <summary>How many writes have entered <see cref="Save"/>, including one still parked in the gate.</summary>
        public int StartedWrites => Volatile.Read(ref _startedWrites);

        private int _startedWrites;

        public ScanSession? Load(string profileId) => _inner.Load(profileId);

        public void Save(ScanSession session)
        {
            Interlocked.Increment(ref _startedWrites);
            if (Armed && Interlocked.Exchange(ref _held, 1) == 0)
            {
                Entered.Set();
                Release.Wait(TimeSpan.FromSeconds(10));
            }

            _inner.Save(session);
        }

        public void Delete(string profileId) => _inner.Delete(profileId);
    }

    /// <summary>
    /// Holds the first armed profile save off-thread so a test can observe the run guards while a run is between
    /// its busy-flag reservation and the run itself (refactors/05: the scan's and the cleanup's guard must each
    /// already be held there).
    /// </summary>
    private sealed class GatedProfileStore : IProfileStore
    {
        private readonly IProfileStore _inner;
        private int _held;

        public GatedProfileStore(IProfileStore inner)
        {
            _inner = inner;
        }

        public bool Armed { get; set; }

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        public IReadOnlyList<Profile> LoadProfiles() => _inner.LoadProfiles();

        public void SaveProfile(Profile profile)
        {
            if (Armed && Interlocked.Exchange(ref _held, 1) == 0)
            {
                Entered.Set();
                Release.Wait(TimeSpan.FromSeconds(10));
            }

            _inner.SaveProfile(profile);
        }

        public void DeleteProfile(string profileId) => _inner.DeleteProfile(profileId);
    }

    /// <summary>
    /// Fails the profile write it is told to fail, so a test can observe the state a run leaves behind when the
    /// write it started with faults (refactors/05 pass 12: the guard taken ahead of that write has to come back).
    /// </summary>
    private sealed class FaultyProfileStore : IProfileStore
    {
        private readonly IProfileStore _inner;

        public FaultyProfileStore(IProfileStore inner)
        {
            _inner = inner;
        }

        public bool ThrowOnSave { get; set; }

        public IReadOnlyList<Profile> LoadProfiles() => _inner.LoadProfiles();

        public void SaveProfile(Profile profile)
        {
            if (ThrowOnSave)
            {
                throw new InvalidOperationException("fictional profile write failure");
            }

            _inner.SaveProfile(profile);
        }

        public void DeleteProfile(string profileId) => _inner.DeleteProfile(profileId);
    }

    /// <summary>
    /// Holds the first armed settings write short of the store so a test can observe what a caller does while a
    /// settings save the user started has not landed yet (refactors/05 pass 12: the reload that follows the settings
    /// dialog may not run on ahead of it).
    /// </summary>
    private sealed class GatedSettingsStore : ISettingsStore
    {
        private readonly ISettingsStore _inner;
        private int _held;

        public GatedSettingsStore(ISettingsStore inner)
        {
            _inner = inner;
        }

        public bool Armed { get; set; }

        public ManualResetEventSlim WriteEntered { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        public UserSettings Load() => _inner.Load();

        public void Save(UserSettings settings)
        {
            if (Armed && Interlocked.Exchange(ref _held, 1) == 0)
            {
                WriteEntered.Set();
                Release.Wait(TimeSpan.FromSeconds(10));
            }

            _inner.Save(settings);
        }
    }

    private sealed class GatedFileSystem : IFileSystemEnumerator, IDisposable
    {
        private readonly IFileSystemEnumerator _inner;
        private readonly string _gatePath;
        private int _entered;

        public GatedFileSystem(IFileSystemEnumerator inner, string gatePath)
        {
            _inner = inner;
            _gatePath = gatePath;
        }

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Gate { get; } = new(false);

        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public bool FileExists(string path) => _inner.FileExists(path);

        public DirectoryListing ListDirectory(string path)
        {
            if (PathText.EqualsPath(path, _gatePath) && Interlocked.Exchange(ref _entered, 1) == 0)
            {
                Entered.Set();
                Gate.Wait(TimeSpan.FromSeconds(10));
            }

            return _inner.ListDirectory(path);
        }

        public DateTime? GetDirectoryLastWriteTimeUtc(string path) => _inner.GetDirectoryLastWriteTimeUtc(path);

        public string? ReadTextFile(string path, int maxLength) => _inner.ReadTextFile(path, maxLength);

        public DirectoryMeasure MeasureDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken,
            IReadOnlySet<string>? excludedDirectories = null)
        {
            return _inner.MeasureDirectory(path, check, cancellationToken, excludedDirectories);
        }

        public DirectoryMeasure VerifyDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken)
        {
            return _inner.VerifyDirectory(path, check, cancellationToken);
        }

        public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
        {
            return _inner.FindLargestFiles(rootPath, maxResults, cancellationToken);
        }

        public void Dispose()
        {
            Entered.Dispose();
            Gate.Dispose();
        }
    }

    private sealed class GatedMeasureFileSystem : IFileSystemEnumerator, IDisposable
    {
        private readonly IFileSystemEnumerator _inner;
        private readonly string _gatePath;
        private int _entered;

        public GatedMeasureFileSystem(IFileSystemEnumerator inner, string gatePath)
        {
            _inner = inner;
            _gatePath = gatePath;
        }

        public bool Armed { get; set; }

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Gate { get; } = new(false);

        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public bool FileExists(string path) => _inner.FileExists(path);

        public DirectoryListing ListDirectory(string path) => _inner.ListDirectory(path);

        public DateTime? GetDirectoryLastWriteTimeUtc(string path) => _inner.GetDirectoryLastWriteTimeUtc(path);

        public string? ReadTextFile(string path, int maxLength) => _inner.ReadTextFile(path, maxLength);

        public DirectoryMeasure MeasureDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken,
            IReadOnlySet<string>? excludedDirectories = null)
        {
            WaitIfArmed(path);
            return _inner.MeasureDirectory(path, check, cancellationToken, excludedDirectories);
        }

        public DirectoryMeasure VerifyDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken)
        {
            WaitIfArmed(path);
            return _inner.VerifyDirectory(path, check, cancellationToken);
        }

        public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
        {
            return _inner.FindLargestFiles(rootPath, maxResults, cancellationToken);
        }

        public void Dispose()
        {
            Entered.Dispose();
            Gate.Dispose();
        }

        private void WaitIfArmed(string path)
        {
            if (Armed && PathText.EqualsPath(path, _gatePath) && Interlocked.Exchange(ref _entered, 1) == 0)
            {
                Entered.Set();
                Gate.Wait(TimeSpan.FromSeconds(10));
            }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        condition().Should().BeTrue();
    }

    /// <summary>
    /// Polls a condition for a bounded time and reports whether it appeared. A test uses the false answer to state
    /// that a step had to wait for something rather than running on ahead of it.
    /// </summary>
    private static async Task<bool> ConditionAppearsAsync(Func<bool> condition, TimeSpan budget)
    {
        var deadline = DateTime.UtcNow.Add(budget);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(10);
        }

        return condition();
    }

    /// <summary>
    /// Runs a workflow with no synchronization context so progress callbacks run inline on the
    /// workflow thread, as they do in headless callers, instead of on xUnit's parallel context.
    /// </summary>
    private static Task RunHeadlessAsync(Func<Task> action)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            return action();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }
}
