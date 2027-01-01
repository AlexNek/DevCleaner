using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class CachingSettingsStoreTests
{
    [Fact]
    public void Load_reads_the_inner_store_once_and_returns_the_same_instance()
    {
        var inner = new CountingSettingsStore { Settings = new UserSettings { AgeThresholdDays = 30 } };
        var store = new CachingSettingsStore(inner);

        var first = store.Load();
        var second = store.Load();
        var third = store.Load();

        inner.LoadCalls.Should().Be(1);
        first.AgeThresholdDays.Should().Be(30);
        second.Should().BeSameAs(first);
        third.Should().BeSameAs(first);
    }

    [Fact]
    public void Save_writes_the_inner_store_once_and_the_next_Load_returns_the_saved_value()
    {
        var inner = new CountingSettingsStore { Settings = new UserSettings { AgeThresholdDays = 30 } };
        var store = new CachingSettingsStore(inner);
        store.Load();
        var updated = new UserSettings { AgeThresholdDays = 90, DefaultArchiveDirectory = @"D:\archive" };

        store.Save(updated);
        var reloaded = store.Load();

        inner.SaveCalls.Should().Be(1);
        inner.LoadCalls.Should().Be(1);
        reloaded.Should().BeSameAs(updated);
        reloaded.AgeThresholdDays.Should().Be(90);
        reloaded.DefaultArchiveDirectory.Should().Be(@"D:\archive");
    }

    [Fact]
    public void Save_makes_a_later_Load_see_the_change_without_an_inner_read()
    {
        var inner = new CountingSettingsStore();
        var store = new CachingSettingsStore(inner);

        store.Save(new UserSettings { DefaultArchiveDirectory = @"D:\archive" });
        var reloaded = store.Load();

        inner.LoadCalls.Should().Be(0);
        reloaded.DefaultArchiveDirectory.Should().Be(@"D:\archive");
    }

    [Fact]
    public void Parallel_loads_share_one_inner_read_and_one_instance()
    {
        var inner = new CountingSettingsStore { Settings = new UserSettings { AgeThresholdDays = 7 } };
        var store = new CachingSettingsStore(inner);
        var results = new UserSettings[32];

        Parallel.For(0, results.Length, index => results[index] = store.Load());

        inner.LoadCalls.Should().Be(1);
        results.Should().OnlyContain(settings => ReferenceEquals(settings, results[0]));
    }

    [Fact]
    public void Constructor_rejects_a_missing_inner_store()
    {
        Action act = () => new CachingSettingsStore(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Saved_sessions_directory_is_used_by_the_next_session_store_operation()
    {
        using var temp = new TempDirectory();
        var settingsStore = new CachingSettingsStore(new JsonSettingsStore(temp.Combine("settings.json"), NullLogger.Instance));
        var first = temp.Combine("sessions-a");
        var second = temp.Combine("sessions-b");
        var sessions = new JsonScanSessionStore(
            () => string.IsNullOrWhiteSpace(settingsStore.Load().DiscoverySessionDirectory) ? first : second,
            NullLogger.Instance);

        sessions.Save(new ScanSession { ProfileId = "p1" });
        settingsStore.Save(new UserSettings { DiscoverySessionDirectory = second });
        sessions.Save(new ScanSession { ProfileId = "p2" });

        File.Exists(Path.Combine(first, "p1.json")).Should().BeTrue();
        File.Exists(Path.Combine(second, "p2.json")).Should().BeTrue();
        File.Exists(Path.Combine(first, "p2.json")).Should().BeFalse();
    }

    [Fact]
    public void A_failed_settings_write_leaves_the_cache_serving_the_record_on_disk()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        var store = new CachingSettingsStore(new JsonSettingsStore(settingsPath, NullLogger.Instance));
        store.Save(new UserSettings { AgeThresholdDays = 30, DiscoverySessionDirectory = temp.Combine("sessions-a") });

        // A drive that will not take the write, without needing one: the file is held open exclusively, so the staged
        // move fails, JsonFileHelper.TryWrite returns false and the settings store is the only one who learns it.
        using (new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store.Save(new UserSettings { AgeThresholdDays = 90, DiscoverySessionDirectory = temp.Combine("sessions-b") });
        }

        // The file kept the previous record, so a fresh process loads that one.
        new JsonSettingsStore(settingsPath, NullLogger.Instance).Load().AgeThresholdDays.Should().Be(30);
        Directory.EnumerateFiles(temp.Path, "*.tmp").Should().BeEmpty();

        // And the cache must not claim more than the file does: this is what the session and index stores read.
        store.Load().AgeThresholdDays.Should().Be(30, "a settings write that never reached the file must not be published as stored");
        store.Load().DiscoverySessionDirectory.Should().Be(temp.Combine("sessions-a"));
    }

    [Fact]
    public void A_settings_directory_that_never_reached_the_file_does_not_move_the_session_store()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        var first = temp.Combine("sessions-a");
        var second = temp.Combine("sessions-b");
        var settingsStore = new CachingSettingsStore(new JsonSettingsStore(settingsPath, NullLogger.Instance));
        // The shipped wiring (App.xaml.cs:157/309-314): the store resolves its directory from the settings record on
        // every call, falling back to the default folder when the setting is empty.
        var sessions = new JsonScanSessionStore(
            () => string.IsNullOrWhiteSpace(settingsStore.Load().DiscoverySessionDirectory)
                ? first
                : settingsStore.Load().DiscoverySessionDirectory!,
            NullLogger.Instance);
        settingsStore.Save(new UserSettings());
        sessions.Save(new ScanSession { ProfileId = "p1" });

        using (new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            settingsStore.Save(new UserSettings { DiscoverySessionDirectory = second });
        }

        sessions.Save(new ScanSession { ProfileId = "p2" });

        File.Exists(Path.Combine(first, "p1.json")).Should().BeTrue();
        File.Exists(Path.Combine(first, "p2.json")).Should().BeTrue(
            "a refused settings write must not reroute later saves to a directory the settings file never named");
        File.Exists(Path.Combine(second, "p2.json")).Should().BeFalse();

        // The restart the report names: a fresh cache over the same file resolves the directory the writes went to.
        var restarted = new CachingSettingsStore(new JsonSettingsStore(settingsPath, NullLogger.Instance));
        var reloaded = restarted.Load().DiscoverySessionDirectory;
        (string.IsNullOrWhiteSpace(reloaded) ? first : reloaded).Should().Be(first);
    }

    [Fact]
    public void A_transient_read_failure_yields_defaults_without_sealing_the_cache_and_a_later_load_retries_the_inner()
    {
        var inner = new FlakyLoadStore { Settings = new UserSettings { AgeThresholdDays = 42 } };
        inner.FailNext = true;
        var store = new CachingSettingsStore(inner);

        // The first read fails transiently: the caller still gets a record (defaults), but the cache must not
        // adopt it — otherwise every later read in the process inherits the stand-in for a value the file does
        // not actually hold.
        var first = store.Load();
        first.AgeThresholdDays.Should().Be(new UserSettings().AgeThresholdDays,
            "the transient read failed and the decorator returns defaults as the stand-in");

        inner.FailNext = false;
        var second = store.Load();
        second.AgeThresholdDays.Should().Be(42,
            "a transient failure must leave the cache cold so a later load retries the inner store");
        inner.LoadCalls.Should().Be(2, "the failed read must not have populated the cache");
    }

    [Fact]
    public void A_missing_file_is_reported_as_a_successful_read_and_the_cache_keeps_the_defaults()
    {
        var inner = new FlakyLoadStore { Settings = new UserSettings(), MissingFile = true };
        var store = new CachingSettingsStore(inner);

        var first = store.Load();
        var second = store.Load();

        first.AgeThresholdDays.Should().Be(new UserSettings().AgeThresholdDays);
        second.Should().BeSameAs(first);
        inner.LoadCalls.Should().Be(1,
            "a settings file that has never been written is what the defaults describe; the cache is allowed to keep that answer");
    }

    /// <summary>A store that reports its read outcome through <see cref="ISettingsLoadReporter"/> on demand.</summary>
    private sealed class FlakyLoadStore : ISettingsLoadReporter
    {
        private int _loadCalls;

        public UserSettings Settings { get; set; } = new();

        /// <summary>When true the next read reports a transient failure and hands back defaults.</summary>
        public bool FailNext { get; set; }

        /// <summary>When true the store behaves as if no file exists: a successful read of the defaults.</summary>
        public bool MissingFile { get; set; }

        public int LoadCalls => Volatile.Read(ref _loadCalls);

        public UserSettings Load()
        {
            _ = TryLoad(out var settings);
            return settings;
        }

        public void Save(UserSettings settings) => Settings = settings;

        public bool TryLoad(out UserSettings settings)
        {
            Interlocked.Increment(ref _loadCalls);
            if (FailNext)
            {
                settings = new UserSettings();
                return false;
            }

            if (MissingFile)
            {
                settings = new UserSettings();
                return true;
            }

            settings = Settings;
            return true;
        }
    }

    private sealed class CountingSettingsStore : ISettingsStore
    {
        private int _loadCalls;
        private int _saveCalls;

        public UserSettings Settings { get; set; } = new();

        public int LoadCalls => Volatile.Read(ref _loadCalls);

        public int SaveCalls => Volatile.Read(ref _saveCalls);

        public UserSettings Load()
        {
            Interlocked.Increment(ref _loadCalls);
            return Settings;
        }

        public void Save(UserSettings settings)
        {
            Interlocked.Increment(ref _saveCalls);
            Settings = settings;
        }
    }
}
