using System.IO;
using System.Threading;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class JsonHistoryStoreTests
{
    [Fact]
    public void LoadIndex_returns_empty_when_nothing_was_recorded()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);

        store.LoadIndex().Should().BeEmpty();
        store.LoadRun("missing").Should().BeNull();
    }

    [Fact]
    public void AppendRun_writes_run_file_and_summarized_newest_first_index()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var older = Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var newer = Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        store.AppendRun(older, 10);
        store.AppendRun(newer, 10);

        File.Exists(Path.Combine(temp.Combine("history"), "run-1.jsonl")).Should().BeTrue();
        File.Exists(Path.Combine(temp.Combine("history"), "run-2.jsonl")).Should().BeTrue();
        File.Exists(Path.Combine(temp.Combine("history"), "index.json")).Should().BeTrue();

        var index = store.LoadIndex();
        index.Select(summary => summary.Id).Should().Equal("run-2", "run-1");
        var summary = index[0];
        summary.StartedUtc.Should().Be(newer.StartedUtc);
        summary.CompletedUtc.Should().Be(newer.CompletedUtc);
        summary.ProfileName.Should().Be("My profile");
        summary.EntryCount.Should().Be(6);
        summary.RecycledCount.Should().Be(1);
        summary.MovedCount.Should().Be(1);
        summary.RemovedCount.Should().Be(1);
        summary.SkippedCount.Should().Be(1);
        summary.FailedCount.Should().Be(1);
        summary.CancelledCount.Should().Be(1);
        summary.TotalSizeBytes.Should().Be(2100);
    }

    [Fact]
    public void LoadRun_round_trips_header_and_entries()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var run = Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        store.AppendRun(run, 10);

        var loaded = store.LoadRun("RUN-1");

        loaded.Should().NotBeNull();
        loaded!.Id.Should().Be("run-1");
        loaded.StartedUtc.Should().Be(run.StartedUtc);
        loaded.CompletedUtc.Should().Be(run.CompletedUtc);
        loaded.ProfileName.Should().Be("My profile");
        loaded.Entries.Should().BeEquivalentTo(run.Entries);
        var lines = File.ReadAllLines(Path.Combine(temp.Combine("history"), "run-1.jsonl"));
        lines[0].Should().Contain("\"kind\":\"run\"");
        lines[0].Should().Contain("\"id\":\"run-1\"");
        lines.Should().HaveCount(7);
    }

    [Fact]
    public void AppendRun_replaces_existing_run_with_same_identifier()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var started = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        store.AppendRun(Run("run-1", started), 10);
        var replacement = Run("RUN-1", started) with
        {
            Entries = [Entry(ActionOutcome.Recycled, 50)],
        };

        store.AppendRun(replacement, 10);

        store.LoadIndex().Should().ContainSingle().Which.Id.Should().Be("RUN-1");
        store.LoadRun("run-1")!.Entries.Should().HaveCount(1);
    }

    [Fact]
    public void AppendRun_leaves_no_temp_file_behind()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var directory = temp.Combine("history");

        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);

        File.Exists(Path.Combine(directory, "run-1.jsonl")).Should().BeTrue();
        Directory.EnumerateFiles(directory, "*.tmp").Should().BeEmpty();
        File.Exists(Path.Combine(directory, "run-1.jsonl.tmp")).Should().BeFalse();
    }

    [Fact]
    public void AppendRun_keeps_the_previous_run_file_byte_identical_when_the_staged_write_fails()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var directory = temp.Combine("history");
        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        var runPath = Path.Combine(directory, "run-1.jsonl");
        var before = File.ReadAllBytes(runPath);
        var indexBefore = File.ReadAllBytes(Path.Combine(directory, "index.json"));
        // A directory occupying the staged path makes the write fail; the existing run must survive.
        Directory.CreateDirectory(runPath + ".tmp");

        store.AppendRun(
            Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)) with { Entries = [Entry(ActionOutcome.Recycled, 50)] },
            10);

        File.ReadAllBytes(runPath).Should().Equal(before);
        File.ReadAllBytes(Path.Combine(directory, "index.json")).Should().Equal(indexBefore);
        store.LoadRun("run-1")!.Entries.Should().HaveCount(6);
    }

    [Fact]
    public void AppendRun_prunes_oldest_runs_beyond_retention()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        store.AppendRun(Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        store.AppendRun(Run("run-3", new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc)), 2);

        store.LoadIndex().Select(summary => summary.Id).Should().Equal("run-3", "run-2");
        File.Exists(Path.Combine(temp.Combine("history"), "run-1.jsonl")).Should().BeFalse();
        File.Exists(Path.Combine(temp.Combine("history"), "run-2.jsonl")).Should().BeTrue();
        store.LoadRun("run-1").Should().BeNull();
    }

    [Fact]
    public void AppendRun_treats_non_positive_retention_as_default()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);

        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 0);
        store.AppendRun(Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)), -5);

        store.LoadIndex().Select(summary => summary.Id).Should().Equal("run-2", "run-1");
    }

    [Fact]
    public void DeleteRun_removes_file_and_index_entry()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        store.AppendRun(Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)), 10);

        store.DeleteRun("RUN-1");
        store.DeleteRun("missing");

        store.LoadIndex().Select(summary => summary.Id).Should().Equal("run-2");
        File.Exists(Path.Combine(temp.Combine("history"), "run-1.jsonl")).Should().BeFalse();
        File.Exists(Path.Combine(temp.Combine("history"), "run-2.jsonl")).Should().BeTrue();
    }

    [Fact]
    public void Clear_removes_run_files_index_and_keeps_unrelated_files()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        var otherFile = Path.Combine(temp.Combine("history"), "notes.txt");
        File.WriteAllText(otherFile, "keep");

        store.Clear();

        store.LoadIndex().Should().BeEmpty();
        File.Exists(Path.Combine(temp.Combine("history"), "run-1.jsonl")).Should().BeFalse();
        File.Exists(Path.Combine(temp.Combine("history"), "index.json")).Should().BeFalse();
        File.Exists(otherFile).Should().BeTrue();
    }

    [Fact]
    public void Two_overlapping_deletes_never_leave_an_index_entry_without_its_run_file()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("history");
        var gate = new GatedWarningLogger("Could not delete history run file for");
        var store = new JsonHistoryStore(directory, gate);
        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        store.AppendRun(Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        var lockedPath = Path.Combine(directory, "run-1.jsonl");

        // Holding run-1's file open makes its deletion fail, so the first delete stops on that failure log —
        // after it has read the index and before it writes the filtered one back.
        using (new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var held = Task.Run(() => store.DeleteRun("run-1"));
            gate.WaitForHold(TimeSpan.FromSeconds(10)).Should().BeTrue("because the first delete must reach its failed file removal");

            var second = Task.Run(() => store.DeleteRun("run-2"));
            second.Wait(TimeSpan.FromMilliseconds(250)).Should().BeFalse("because a second index write must not overlap the one in flight");

            gate.Release();
            held.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
            second.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
        }

        // Whichever order the two writes took, the persisted index may not name a run whose file is gone: such a
        // row cannot be opened or exported and survives a restart.
        foreach (var summary in store.LoadIndex())
        {
            File.Exists(Path.Combine(directory, summary.Id + ".jsonl"))
                .Should().BeTrue($"because the index still lists '{summary.Id}' after its run file was removed");
        }
    }

    [Fact]
    public void An_index_read_waits_for_the_delete_that_is_rewriting_the_index()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("history");
        var gate = new GatedWarningLogger("Could not delete history run file for");
        var store = new JsonHistoryStore(directory, gate);
        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        store.AppendRun(Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)), 10);

        // The delete has read the index and stopped on the run file held open here, before its filtered index is
        // written. A read taken beside that write holds index.json for reading only, which refuses the delete
        // access the atomic replacement needs: the write fails, is dropped, and the deleted row stays listed.
        using (new FileStream(Path.Combine(directory, "run-1.jsonl"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var held = Task.Run(() => store.DeleteRun("run-1"));
            gate.WaitForHold(TimeSpan.FromSeconds(10)).Should().BeTrue("because the delete must reach its failed file removal");

            var read = Task.Run(store.LoadIndex);
            read.Wait(TimeSpan.FromMilliseconds(250)).Should().BeFalse("because a read may not overlap the index write in flight");

            gate.Release();
            held.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
            read.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue("the read that waited lands once the write it deferred to is done");
            read.Result.Select(summary => summary.Id).Should().Equal(new[] { "run-2" },
                "because a read that overlapped the delete returned the list as it looked before it");
        }
    }

    [Fact]
    public void Clear_history_waits_for_an_in_flight_delete_instead_of_racing_its_index_write()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("history");
        var gate = new GatedWarningLogger("Could not delete history run file for");
        var store = new JsonHistoryStore(directory, gate);
        store.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        store.AppendRun(Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        var lockedPath = Path.Combine(directory, "run-1.jsonl");

        using (new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var held = Task.Run(() => store.DeleteRun("run-1"));
            gate.WaitForHold(TimeSpan.FromSeconds(10)).Should().BeTrue("because the reported sequence starts with a delete already in flight");

            var clear = Task.Run(store.Clear);
            clear.Wait(TimeSpan.FromMilliseconds(250)).Should().BeFalse("because the confirmed clear must not remove files beside that delete");

            gate.Release();
            held.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
            clear.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
        }

        // The clear that had to wait is still the later writer. It stops on the file this test holds open, so it
        // leaves the delete's own list standing; once the handle is gone the confirmed clear finishes and nothing
        // the earlier mutation wrote survives it.
        store.Clear();
        store.LoadIndex().Should().BeEmpty("because the clear that ran last is the user's confirmed decision");
        Directory.EnumerateFiles(directory, "*.jsonl").Should().BeEmpty();
    }

    [Fact]
    public void LoadRun_skips_malformed_and_blank_entry_lines()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var run = Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        store.AppendRun(run, 10);
        var path = Path.Combine(temp.Combine("history"), "run-1.jsonl");
        var headerLine = File.ReadAllLines(path)[0];
        var validEntry = File.ReadAllLines(path)[1];
        File.WriteAllLines(path, [headerLine, "{ broken", validEntry, string.Empty]);

        var loaded = store.LoadRun("run-1");

        loaded.Should().NotBeNull();
        loaded!.Id.Should().Be("run-1");
        loaded.Entries.Should().HaveCount(1);
    }

    [Fact]
    public void LoadRun_returns_null_for_empty_or_malformed_run_file()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("history");
        Directory.CreateDirectory(directory);
        var store = CreateStore(temp);
        File.WriteAllText(Path.Combine(directory, "empty.jsonl"), string.Empty);
        File.WriteAllText(Path.Combine(directory, "blank.jsonl"), "   \n  \n");
        File.WriteAllText(Path.Combine(directory, "broken.jsonl"), "{ broken");

        store.LoadRun("empty").Should().BeNull();
        store.LoadRun("blank").Should().BeNull();
        store.LoadRun("broken").Should().BeNull();
    }

    [Fact]
    public void LoadIndex_returns_empty_for_malformed_index_and_sorts_unsorted_index()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("history");
        Directory.CreateDirectory(directory);
        var store = CreateStore(temp);
        var indexPath = Path.Combine(directory, "index.json");
        File.WriteAllText(indexPath, "{ broken");
        store.LoadIndex().Should().BeEmpty();

        File.WriteAllText(
            indexPath,
            """
            [
              {"id":"run-1","startedUtc":"2025-01-01T00:00:00Z"},
              {"id":"run-2","startedUtc":"2025-02-01T00:00:00Z"}
            ]
            """);
        store.LoadIndex().Select(summary => summary.Id).Should().Equal("run-2", "run-1");
    }

    [Fact]
    public void Run_file_name_is_sanitized_for_identifier()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        store.AppendRun(Run("run:bad/name", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);

        File.Exists(Path.Combine(temp.Combine("history"), "run_bad_name.jsonl")).Should().BeTrue();
        store.LoadRun("run:bad/name")!.Id.Should().Be("run:bad/name");
    }

    [Fact]
    public void AppendRun_rejects_null_run()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);

        Action act = () => store.AppendRun(null!, 10);

        act.Should().Throw<ArgumentNullException>();
    }

    private static JsonHistoryStore CreateStore(TempDirectory temp)
    {
        return new JsonHistoryStore(temp.Combine("history"), NullLogger.Instance);
    }

    private static CleanupRunRecord Run(string id, DateTime startedUtc)
    {
        return new CleanupRunRecord
        {
            Id = id,
            StartedUtc = startedUtc,
            CompletedUtc = startedUtc.AddMinutes(2),
            ProfileName = "My profile",
            Entries =
            [
                Entry(ActionOutcome.Recycled, 100),
                Entry(ActionOutcome.Moved, 200) with { ArchiveDestination = @"D:\archive\root\dist" },
                Entry(ActionOutcome.Removed, 300),
                Entry(ActionOutcome.Skipped, 400) with { FailureReason = "Excluded; skipped." },
                Entry(ActionOutcome.Failed, 500) with { FailureReason = "Recycle Bin failed." },
                Entry(ActionOutcome.Cancelled, 600) with { FailureReason = "Cancelled before processing." },
            ],
        };
    }

    private static HistoryEntry Entry(ActionOutcome outcome, long sizeBytes)
    {
        return new HistoryEntry
        {
            TimestampUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            RootPath = @"C:\test\root",
            CandidatePath = @"C:\test\root\bin",
            SourceName = ".NET / C#",
            Decision = CleanupDecision.Recycle,
            Outcome = outcome,
            SizeBytes = sizeBytes,
            FileCount = 1,
        };
    }

    /// <summary>
    /// Logger fake that holds the reporting thread inside the store once it logs the warning a test aims at, so
    /// another mutation can be driven into the middle of that operation's read-modify-write of the index.
    /// </summary>
    private sealed class GatedWarningLogger : ILogger
    {
        private readonly string _captured;
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ManualResetEventSlim _release = new(false);

        public GatedWarningLogger(string captured)
        {
            _captured = captured;
        }

        public bool WaitForHold(TimeSpan timeout) => _entered.Wait(timeout);

        public void Release() => _release.Set();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!formatter(state, exception).Contains(_captured, StringComparison.Ordinal))
            {
                return;
            }

            _entered.Set();
            _release.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
        }
    }
}
