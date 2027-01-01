using System.IO;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using DevCleaner.UI.Test.Fakes;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DevCleaner.UI.Test;

/// <summary>
/// The coalescing session-save queue (refactors/05 D2) driven through a real <see cref="ScanSessionHandler"/> over a
/// gated in-memory store, so a write can be held mid-flight and the write count, order and voiding are observable.
/// </summary>
public sealed class SessionSaveQueueTests : IDisposable
{
    private readonly GatedScanSessionStore _store = new();
    private readonly RecordingLogger _logger = new();
    private readonly SessionSaveQueue _queue;

    public SessionSaveQueueTests()
    {
        _queue = new SessionSaveQueue(new ScanSessionHandler(_store, new FakeClock()), _logger);
    }

    public void Dispose() => _queue.Dispose();

    [Fact]
    public async Task Schedule_returns_immediately_while_the_first_write_is_blocked()
    {
        _store.BlockWrites = true;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));
        _store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        var returned = Task.Run(() => _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(2))))
            .Wait(TimeSpan.FromSeconds(5));

        returned.Should().BeTrue();
        _store.StartedWrites.Should().Be(1);
        _store.Release();
        await _queue.FlushAsync();
        _store.SavedElapsed.Should().Equal(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Many_schedules_during_a_blocked_write_cost_two_writes_and_the_latest_snapshot_lands_last()
    {
        _store.BlockWrites = true;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));
        _store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(2)));
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(3)));
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(4)));

        _store.Release();
        await _queue.FlushAsync();

        _store.StartedWrites.Should().Be(2);
        _store.SavedElapsed.Should().Equal(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4));
    }

    [Fact]
    public async Task VoidAsync_before_a_delete_leaves_no_file_and_the_flush_never_recreates_it()
    {
        _store.BlockWrites = true;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));
        _store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        _queue.Schedule("p2", Snapshot(TimeSpan.FromSeconds(2)));

        var voided = _queue.VoidAsync("p2");
        _store.Release();
        await voided;
        _store.Delete("p2");

        _store.DeletedProfileIds.Should().Equal("p2");
        await _queue.FlushAsync();
        _store.Load("p1").Should().NotBeNull();
        _store.Load("p2").Should().BeNull();
        _store.SavedElapsed.Should().Equal(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task A_suspended_profile_drops_snapshots_until_the_suspension_is_released()
    {
        // The delete flow suspends its profile before its first await so a raise in the drain-to-selection window
        // cannot queue the deleted profile's snapshot back behind the drain.
        var suspension = _queue.Suspend("p1");
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));
        _queue.Schedule("p2", Snapshot(TimeSpan.FromSeconds(2)));

        await _queue.FlushAsync();

        _store.Load("p1").Should().BeNull("a snapshot for a profile whose deletion is in progress is dropped, not queued");
        _store.Load("p2").Should().NotBeNull("suspending one profile leaves the other profiles writing");
        _logger.Messages.Should().Contain(message => message.Contains("deletion is in progress", StringComparison.Ordinal));

        suspension.Dispose();
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(3)));
        await _queue.FlushAsync();

        _store.Load("p1").Should().NotBeNull("once the delete finished the profile may save sessions again");
    }

    [Fact]
    public void FlushAsync_completes_only_once_the_pending_write_is_done()
    {
        _store.BlockWrites = true;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));
        _store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        var flush = _queue.FlushAsync();
        flush.IsCompleted.Should().BeFalse();

        _store.Release();
        flush.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        _store.Load("p1").Should().NotBeNull();
    }

    [Fact]
    public async Task Dispose_writes_the_pending_snapshot_and_tolerates_the_in_flight_one()
    {
        _store.BlockWrites = true;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));
        _store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(2)));

        var disposed = Task.Run(_queue.Dispose);
        // Only the write already in flight stays held; a write the exit flush starts now commits at once.
        _store.BlockWrites = false;
        disposed.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
        _store.Release();
        await _queue.FlushAsync();

        _store.Load("p1")!.Elapsed.Should().Be(
            TimeSpan.FromSeconds(2),
            "the newest snapshot has to be the one that survives the exit flush, not the write it queued behind");
        _store.SavedElapsed.Should().Equal(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Dispose_that_gives_up_on_a_stuck_write_leaves_the_queued_one_to_the_same_writer()
    {
        _store.BlockWrites = true;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));
        _store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(2)));

        // The bounded exit wait expires while the older snapshot is still being written. Writing the newer one here
        // would be a second writer of the same path, and the older snapshot it is mid-way through lands last.
        var disposed = Task.Run(_queue.Dispose);
        disposed.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();

        _logger.Messages.Should().Contain(
            message => message.Contains("still running", StringComparison.Ordinal),
            "giving up on the in-flight write has to be reported rather than papered over with a second write");
        _store.Release();
        await _queue.FlushAsync();

        _store.MaxConcurrentWrites.Should().Be(1);
        _store.Load("p1")!.Elapsed.Should().Be(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Dispose_writes_the_leftover_after_the_in_flight_write_of_the_same_profile_instead_of_beside_it()
    {
        _store.BlockWrites = true;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));
        _store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(2)));
        // Only the write already in flight stays held. A write the exit flush starts now commits at once, which is
        // what made the old ordering observable: the leftover landed while the older snapshot was still being written.
        _store.BlockWrites = false;

        var disposed = Task.Run(_queue.Dispose);
        // Wait for the disposal entry log rather than a fixed delay: releasing earlier races the Dispose thread and
        // the assertion passes on the pre-drain case, releasing later risks pushing past the exit timeout. The test
        // should key on the observable moment Dispose entered its drain, not on how long the machine happens to take.
        WaitForLog("Disposing the session save queue");
        _store.Release();

        disposed.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
        _store.MaxConcurrentWrites.Should().Be(1);
        _store.SavedElapsed.Should().Equal(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Schedule_after_dispose_is_a_logged_no_op()
    {
        _queue.Dispose();

        var act = () => _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));

        act.Should().NotThrow();
        _store.StartedWrites.Should().Be(0);
        _logger.Messages.Should().Contain(message => message.Contains("p1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_store_failure_is_logged_and_leaves_the_queue_usable()
    {
        _store.FailWrites = true;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(1)));

        _queue.FlushAsync().Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        _store.Load("p1").Should().BeNull();
        _logger.Messages.Should().Contain(message => message.Contains("p1", StringComparison.Ordinal));
        _store.FailWrites = false;
        _queue.Schedule("p1", Snapshot(TimeSpan.FromSeconds(2)));
        await _queue.FlushAsync();
        _store.Load("p1").Should().NotBeNull();
    }

    private static SessionSnapshot Snapshot(TimeSpan elapsed) => new([Marked()], [], [], elapsed, false);

    /// <summary>
    /// Polls the recording logger until a message containing <paramref name="needle"/> appears or the wait window
    /// elapses. Fails the test rather than continuing on a missed signal, so a removed log line is caught here
    /// instead of showing up as an ordering flake elsewhere.
    /// </summary>
    private void WaitForLog(string needle, int timeoutMilliseconds = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            if (_logger.Messages.Any(message => message.Contains(needle, StringComparison.Ordinal))) return;
            Thread.Sleep(10);
        }

        Assert.Fail($"expected a log containing \"{needle}\" within {timeoutMilliseconds} ms");
    }

    private static Finding Marked() => new()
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
        LastWriteUtc = new DateTime(2026, 1, 10, 8, 0, 0, DateTimeKind.Utc),
        IsFullyAnalyzed = true,
        SuggestedDecision = CleanupDecision.Recycle,
        Decision = CleanupDecision.Keep,
        Status = FindingStatus.Discovered,
    };

    /// <summary>An in-memory session store that can hold one write in flight and can fail writes on demand.</summary>
    private sealed class GatedScanSessionStore : IScanSessionStore
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, ScanSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<TimeSpan> _elapsed = [];
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ManualResetEventSlim _release = new(false);
        private int _active;
        private int _maxConcurrentWrites;

        public ManualResetEventSlim Entered => _entered;

        /// <summary>The largest number of writes seen inside <see cref="Save"/> at the same moment.</summary>
        public int MaxConcurrentWrites
        {
            get
            {
                lock (_gate)
                {
                    return _maxConcurrentWrites;
                }
            }
        }

        public List<string> DeletedProfileIds { get; } = [];

        /// <summary>The <see cref="ScanSession.Elapsed"/> of every write that reached the store, in commit order.</summary>
        public List<TimeSpan> SavedElapsed
        {
            get
            {
                lock (_gate)
                {
                    return [.. _elapsed];
                }
            }
        }

        public bool BlockWrites { get; set; }

        public bool FailWrites { get; set; }

        public int StartedWrites { get; private set; }

        public void Release() => _release.Set();

        public ScanSession? Load(string profileId)
        {
            lock (_gate)
            {
                return _sessions.TryGetValue(profileId, out var session) ? session : null;
            }
        }

        public void Save(ScanSession session)
        {
            // Counted on entry: a write held by the gate must still be observable as having started.
            lock (_gate)
            {
                StartedWrites++;
                _active++;
                if (_active > _maxConcurrentWrites)
                {
                    _maxConcurrentWrites = _active;
                }
            }

            try
            {
                if (BlockWrites)
                {
                    _entered.Set();
                    _release.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
                }

                if (FailWrites)
                {
                    throw new IOException("test session store write failure");
                }

                lock (_gate)
                {
                    _sessions[session.ProfileId] = session;
                    _elapsed.Add(session.Elapsed);
                }
            }
            finally
            {
                lock (_gate)
                {
                    _active--;
                }
            }
        }

        public void Delete(string profileId)
        {
            lock (_gate)
            {
                DeletedProfileIds.Add(profileId);
                _sessions.Remove(profileId);
            }
        }
    }

    private sealed class RecordingLogger : ILogger
    {
        private readonly List<string> _messages = [];

        public List<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return [.. _messages];
                }
            }
        }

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
            lock (_messages)
            {
                _messages.Add(formatter(state, exception));
            }
        }
    }
}
