using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class HistoryViewModelTests
{
    [Fact]
    public async Task Refresh_loads_runs_newest_first_and_selects_the_first_run_entries()
    {
        var store = new InMemoryHistoryStore();
        var dialogs = new FakeDialogService();
        var exporter = new FakeReportExporter();
        var older = Run(
            "r1",
            new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc),
            null,
            Entry(CleanupDecision.Recycle, ActionOutcome.Recycled));
        var newer = Run(
            "r2",
            new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc),
            "Work",
            Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\app\bin", 100, 2),
            Entry(CleanupDecision.Archive, ActionOutcome.Moved, @"C:\test\root\app\obj", 2048, 5, archiveDestination: @"D:\test\archive\root\app\obj"),
            Entry(CleanupDecision.DeletePermanently, ActionOutcome.Removed, @"C:\test\root\app\out", 50),
            Entry(CleanupDecision.Recycle, ActionOutcome.Skipped, @"C:\test\root\skip", 10, failureReason: "Candidate changed since scanning; skipped."),
            Entry(CleanupDecision.Recycle, ActionOutcome.Failed, @"C:\test\root\fail", 20, failureReason: "recycle denied"),
            Entry(CleanupDecision.Recycle, ActionOutcome.Cancelled, @"C:\test\root\cancel", 30, failureReason: "Cancelled before processing."));
        store.AppendRun(older, 200);
        store.AppendRun(newer, 200);
        var vm = new HistoryViewModel(new HistoryHandler(store, exporter), dialogs);

        await vm.RefreshCommand.ExecuteAsync(null);

        vm.Runs.Select(run => run.Run.Id).Should().Equal("r2", "r1");
        vm.SelectedRun.Should().BeSameAs(vm.Runs[0]);
        var newerRow = vm.Runs[0];
        newerRow.StartedText.Should().Be(DisplayFormat.LocalTime(newer.StartedUtc));
        newerRow.CompletedText.Should().Be(DisplayFormat.LocalTime(newer.CompletedUtc));
        newerRow.ProfileText.Should().Be("Work");
        newerRow.EntryCount.Should().Be(6);
        newerRow.SizeText.Should().Be("2.2 KB");
        newerRow.OutcomeText.Should().Be("Recycled 1, Archived 1, Removed 1, Skipped 1, Failed 1, Cancelled 1");
        vm.Runs[1].ProfileText.Should().Be("—");
        vm.Runs[1].SizeText.Should().Be("100 B");

        vm.SelectedEntries.Select(entry => entry.OutcomeText).Should().Equal(
            "Recycled", "Moved", "Removed", "Skipped", "Failed", "Cancelled");
        vm.SelectedEntries.Select(entry => entry.DecisionText).Should().Equal(
            "Recycle Bin", "Move to Archive", "Delete permanently", "Recycle Bin", "Recycle Bin", "Recycle Bin");
        vm.SelectedEntries.Select(entry => entry.NotesText).Should().Equal(
            string.Empty,
            @"→ D:\test\archive\root\app\obj",
            string.Empty,
            "Candidate changed since scanning; skipped.",
            "recycle denied",
            "Cancelled before processing.");
        var first = vm.SelectedEntries[0];
        first.TimeText.Should().Be(DisplayFormat.LocalTime(first.Entry.TimestampUtc));
        first.RootPath.Should().Be(@"C:\test\root");
        first.CandidatePath.Should().Be(@"C:\test\root\app\bin");
        first.SourceName.Should().Be(".NET / C#");
        first.SizeText.Should().Be("100 B");
        first.FileCountText.Should().Be("2");
        vm.SelectedEntries[1].SizeText.Should().Be("2.0 KB");
        vm.SelectedEntries[1].FileCountText.Should().Be("5");
    }

    [Fact]
    public async Task Refresh_preserves_the_selected_run_by_id_and_handles_deleted_runs()
    {
        var store = new InMemoryHistoryStore();
        store.AppendRun(Run("r1", new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\a")), 200);
        store.AppendRun(Run("r2", new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\b")), 200);
        var vm = new HistoryViewModel(new HistoryHandler(store, new FakeReportExporter()), new FakeDialogService());
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.SelectedRun = vm.Runs[1];
        await vm.PendingSelectionLoad;

        await vm.RefreshCommand.ExecuteAsync(null);
        vm.SelectedRun!.Run.Id.Should().Be("r1");
        vm.SelectedEntries.Should().ContainSingle().Which.CandidatePath.Should().Be(@"C:\test\root\a");

        store.DeleteRun("r1");
        await vm.RefreshCommand.ExecuteAsync(null);

        vm.Runs.Select(run => run.Run.Id).Should().Equal("r2");
        vm.SelectedRun!.Run.Id.Should().Be("r2");
        vm.SelectedEntries.Should().ContainSingle().Which.CandidatePath.Should().Be(@"C:\test\root\b");

        store.Clear();
        await vm.RefreshCommand.ExecuteAsync(null);

        vm.Runs.Should().BeEmpty();
        vm.SelectedRun.Should().BeNull();
        vm.SelectedEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Selecting_a_run_loads_entries_and_reports_a_run_missing_from_disk()
    {
        var store = new InMemoryHistoryStore();
        store.AppendRun(Run("r1", new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\a")), 200);
        store.AppendRun(Run("r2", new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\b")), 200);
        var vm = new HistoryViewModel(new HistoryHandler(store, new FakeReportExporter()), new FakeDialogService());
        await vm.RefreshCommand.ExecuteAsync(null);

        vm.SelectedRun = vm.Runs[1];
        await vm.PendingSelectionLoad;
        vm.SelectedEntries.Should().ContainSingle().Which.CandidatePath.Should().Be(@"C:\test\root\a");

        vm.SelectedRun = null;
        vm.SelectedEntries.Should().BeEmpty();
        vm.StatusMessage.Should().BeEmpty();

        store.UnloadableRunIds.Add("r1");
        vm.SelectedRun = vm.Runs[1];
        await vm.PendingSelectionLoad;

        vm.SelectedEntries.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Run 'r1' was not found on disk; refresh the list.");
    }

    [Fact]
    public async Task DeleteSelectedRun_requires_a_selection_and_confirmation()
    {
        var store = new InMemoryHistoryStore();
        var dialogs = new FakeDialogService();
        var vm = new HistoryViewModel(new HistoryHandler(store, new FakeReportExporter()), dialogs);

        await vm.DeleteSelectedRunCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Select a history run to delete.");
        dialogs.Confirmations.Should().BeEmpty();

        store.AppendRun(Run("r1", new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled)), 200);
        store.AppendRun(Run("r2", new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled)), 200);
        await vm.RefreshCommand.ExecuteAsync(null);
        dialogs.ConfirmResult = false;

        await vm.DeleteSelectedRunCommand.ExecuteAsync(null);

        var confirmation = dialogs.Confirmations.Should().ContainSingle().Subject;
        confirmation.Title.Should().Be("Delete history run");
        confirmation.Message.Should().Be("Delete the history record 'r2'? Files on disk are not affected.");
        store.Runs.Should().HaveCount(2);
        vm.Runs.Should().HaveCount(2);
        vm.StatusMessage.Should().Be("Select a history run to delete.");

        dialogs.ConfirmResult = true;
        await vm.DeleteSelectedRunCommand.ExecuteAsync(null);

        store.Runs.Select(run => run.Id).Should().Equal("r1");
        vm.Runs.Select(run => run.Run.Id).Should().Equal("r1");
        vm.SelectedRun!.Run.Id.Should().Be("r1");
        vm.StatusMessage.Should().Be("Deleted history run 'r2'.");
    }

    [Fact]
    public async Task ClearHistory_handles_empty_history_and_honors_confirmation()
    {
        var store = new InMemoryHistoryStore();
        var dialogs = new FakeDialogService();
        var vm = new HistoryViewModel(new HistoryHandler(store, new FakeReportExporter()), dialogs);

        await vm.ClearHistoryCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("History is already empty.");
        dialogs.Confirmations.Should().BeEmpty();

        store.AppendRun(Run("r1", new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled)), 200);
        store.AppendRun(Run("r2", new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled)), 200);
        await vm.RefreshCommand.ExecuteAsync(null);
        dialogs.ConfirmResult = false;

        await vm.ClearHistoryCommand.ExecuteAsync(null);

        var confirmation = dialogs.Confirmations.Should().ContainSingle().Subject;
        confirmation.Title.Should().Be("Clear history");
        confirmation.Message.Should().Be("Remove all 2 cleanup runs from local history? This cannot be undone.");
        vm.Runs.Should().HaveCount(2);
        store.Runs.Should().HaveCount(2);

        dialogs.ConfirmResult = true;
        await vm.ClearHistoryCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Local cleanup history cleared.");
        vm.Runs.Should().BeEmpty();
        vm.SelectedRun.Should().BeNull();
        vm.SelectedEntries.Should().BeEmpty();
        store.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task Export_commands_handle_no_selection_cancel_success_and_failures()
    {
        var store = new InMemoryHistoryStore();
        var dialogs = new FakeDialogService();
        var exporter = new FakeReportExporter();
        var vm = new HistoryViewModel(new HistoryHandler(store, exporter), dialogs);

        await vm.ExportHtmlCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Select a history run to export.");
        await vm.ExportCsvCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Select a history run to export.");
        dialogs.SaveFileRequests.Should().BeEmpty();

        store.AppendRun(Run("r1", new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled)), 200);
        store.AppendRun(Run("r2", new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled)), 200);
        await vm.RefreshCommand.ExecuteAsync(null);

        dialogs.SaveFileResults.Enqueue(null);
        await vm.ExportHtmlCommand.ExecuteAsync(null);
        dialogs.SaveFileRequests.Should().HaveCount(1);
        var htmlRequest = dialogs.SaveFileRequests[0];
        htmlRequest.Title.Should().Be("Export HTML report");
        htmlRequest.DefaultFileName.Should().Be("cleanup-history.html");
        htmlRequest.Filter.Should().Be("HTML report (*.html)|*.html");
        exporter.Exports.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Select a history run to export.");

        dialogs.SaveFileResults.Enqueue(@"C:\test\out\report.html");
        await vm.ExportHtmlCommand.ExecuteAsync(null);
        exporter.Exports.Should().ContainSingle();
        exporter.Exports[0].Run.Id.Should().Be("r2");
        exporter.Exports[0].Format.Should().Be(ReportFormat.Html);
        exporter.Exports[0].DestinationPath.Should().Be(@"C:\test\out\report.html");
        vm.StatusMessage.Should().Be(@"Exported run to 'C:\test\out\report.html'.");

        dialogs.SaveFileResults.Enqueue(@"C:\test\out\report.csv");
        await vm.ExportCsvCommand.ExecuteAsync(null);
        var csvRequest = dialogs.SaveFileRequests.Last();
        csvRequest.Title.Should().Be("Export CSV report");
        csvRequest.DefaultFileName.Should().Be("cleanup-history.csv");
        csvRequest.Filter.Should().Be("CSV report (*.csv)|*.csv");
        exporter.Exports.Should().HaveCount(2);
        exporter.Exports[1].Run.Id.Should().Be("r2");
        exporter.Exports[1].Format.Should().Be(ReportFormat.Csv);
        exporter.Exports[1].DestinationPath.Should().Be(@"C:\test\out\report.csv");
        vm.StatusMessage.Should().Be(@"Exported run to 'C:\test\out\report.csv'.");

        exporter.Result = OperationResult.Fail("disk full");
        dialogs.SaveFileResults.Enqueue(@"C:\test\out\fail.csv");
        await vm.ExportCsvCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Export failed: disk full");

        store.UnloadableRunIds.Add("r2");
        dialogs.SaveFileResults.Enqueue(@"C:\test\out\missing.html");
        await vm.ExportHtmlCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Export failed: Run 'r2' was not found in history.");
        exporter.Exports.Should().HaveCount(3);
    }

    private static HistoryEntry Entry(
        CleanupDecision decision,
        ActionOutcome outcome,
        string path = @"C:\test\root\app\bin",
        long sizeBytes = 100,
        int fileCount = 1,
        string? failureReason = null,
        string? archiveDestination = null)
    {
        return new HistoryEntry
        {
            TimestampUtc = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc),
            RootPath = @"C:\test\root",
            CandidatePath = path,
            SourceName = ".NET / C#",
            Decision = decision,
            Outcome = outcome,
            SizeBytes = sizeBytes,
            FileCount = fileCount,
            FailureReason = failureReason,
            ArchiveDestination = archiveDestination,
        };
    }

    private static CleanupRunRecord Run(string id, DateTime startedUtc, string? profileName, params HistoryEntry[] entries)
    {
        return new CleanupRunRecord
        {
            Id = id,
            StartedUtc = startedUtc,
            CompletedUtc = startedUtc.AddMinutes(1),
            ProfileName = profileName,
            Entries = entries,
        };
    }
}
