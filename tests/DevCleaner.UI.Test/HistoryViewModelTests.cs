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

    [Fact]
    public async Task Selecting_a_run_twice_while_the_first_load_is_pending_appends_its_entries_once()
    {
        var inner = new InMemoryHistoryStore();
        inner.AppendRun(Run("r1", new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\a")), 200);
        inner.AppendRun(Run("r2", new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\b")), 200);
        var store = new GatedHistoryStore(inner);
        var vm = new HistoryViewModel(new HistoryHandler(store, new FakeReportExporter()), new FakeDialogService());
        await vm.RefreshCommand.ExecuteAsync(null);

        // The row is selected, left for the other row, then selected again while its first read is still in flight.
        // Both reads end up matching the current selection, so the earlier one is not stale by reference.
        store.ArmRunLoads = true;
        var row = vm.Runs[1];
        vm.SelectedRun = row;
        store.RunEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        var firstLoad = vm.PendingSelectionLoad;
        vm.SelectedRun = vm.Runs[0];
        var otherLoad = vm.PendingSelectionLoad;
        vm.SelectedRun = row;
        var newestLoad = vm.PendingSelectionLoad;
        store.RunRelease.Set();
        await Task.WhenAll(firstLoad, otherLoad, newestLoad);

        vm.SelectedEntries.Should().ContainSingle()
            .Which.CandidatePath.Should().Be(@"C:\test\root\a", "the superseded read must not append a second copy");
    }

    [Fact]
    public async Task A_refresh_that_read_the_index_before_a_delete_does_not_put_the_deleted_run_back()
    {
        var inner = new InMemoryHistoryStore();
        inner.AppendRun(Run("r1", new DateTime(2026, 1, 14, 10, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\a")), 200);
        inner.AppendRun(Run("r2", new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc), "Work", Entry(CleanupDecision.Recycle, ActionOutcome.Recycled, @"C:\test\root\b")), 200);
        var store = new GatedHistoryStore(inner);
        var dialogs = new FakeDialogService { ConfirmResult = true };
        var vm = new HistoryViewModel(new HistoryHandler(store, new FakeReportExporter()), dialogs);
        await vm.RefreshCommand.ExecuteAsync(null);

        // A refresh is left holding the index as it looked before the deletion, and lands after the delete's own
        // refresh has already rebuilt the list.
        store.ArmIndexLoads = true;
        var staleRefresh = vm.RefreshCommand.ExecuteAsync(null);
        store.IndexEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        await vm.DeleteSelectedRunCommand.ExecuteAsync(null);
        vm.Runs.Select(run => run.Run.Id).Should().Equal("r1");

        store.IndexRelease.Set();
        await staleRefresh;

        vm.Runs.Select(run => run.Run.Id).Should().Equal(new[] { "r1" }, "the stale index must not resurrect the deleted run");
    }

    /// <summary>
    /// Wraps a history store and can hold the first armed index read or run read after it has taken its values from
    /// the inner store, so a test controls when a read that is already stale gets to apply itself.
    /// </summary>
    private sealed class GatedHistoryStore : IHistoryStore
    {
        private readonly IHistoryStore _inner;
        private int _heldIndex;
        private int _heldRun;

        public GatedHistoryStore(IHistoryStore inner)
        {
            _inner = inner;
        }

        public bool ArmIndexLoads { get; set; }

        public bool ArmRunLoads { get; set; }

        public ManualResetEventSlim IndexEntered { get; } = new(false);

        public ManualResetEventSlim IndexRelease { get; } = new(false);

        public ManualResetEventSlim RunEntered { get; } = new(false);

        public ManualResetEventSlim RunRelease { get; } = new(false);

        public void AppendRun(CleanupRunRecord run, int retentionRuns) => _inner.AppendRun(run, retentionRuns);

        public IReadOnlyList<HistoryRunSummary> LoadIndex()
        {
            var loaded = _inner.LoadIndex();
            if (ArmIndexLoads && Interlocked.Exchange(ref _heldIndex, 1) == 0)
            {
                IndexEntered.Set();
                IndexRelease.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue(
                    "the test must release the held index read; continuing on a timeout would apply the captured result unheld and skip the overlap the test exercises");
            }

            return loaded;
        }

        public CleanupRunRecord? LoadRun(string runId)
        {
            var loaded = _inner.LoadRun(runId);
            if (ArmRunLoads && Interlocked.Exchange(ref _heldRun, 1) == 0)
            {
                RunEntered.Set();
                RunRelease.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue(
                    "the test must release the held run read; continuing on a timeout would apply the captured result unheld and skip the overlap the test exercises");
            }

            return loaded;
        }

        public void DeleteRun(string runId) => _inner.DeleteRun(runId);

        public void Clear() => _inner.Clear();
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
