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
