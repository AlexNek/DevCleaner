using System.IO;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class StoragePathsTests
{
    [Fact]
    public void Resolves_all_storage_locations_under_root_directory()
    {
        var paths = new StoragePaths(@"C:\test\data");

        paths.RootDirectory.Should().Be(@"C:\test\data");
        paths.TemplatesDirectory.Should().Be(@"C:\test\data\templates");
        paths.RulesDirectory.Should().Be(@"C:\test\data\rules");
        paths.ProfilesDirectory.Should().Be(@"C:\test\data\profiles");
        paths.HistoryDirectory.Should().Be(@"C:\test\data\history");
        paths.SessionsDirectory.Should().Be(@"C:\test\data\sessions");
        paths.LogsDirectory.Should().Be(@"C:\test\data\logs");
        paths.SettingsFilePath.Should().Be(@"C:\test\data\settings.json");
        paths.LogFilePath.Should().Be(@"C:\test\data\logs\devcleaner-.log");
    }

    [Fact]
    public void EnsureDirectories_creates_all_storage_directories()
    {
        using var temp = new TempDirectory();
        var paths = new StoragePaths(temp.Combine("data"));

        paths.EnsureDirectories();

        Directory.Exists(paths.TemplatesDirectory).Should().BeTrue();
        Directory.Exists(paths.RulesDirectory).Should().BeTrue();
        Directory.Exists(paths.ProfilesDirectory).Should().BeTrue();
        Directory.Exists(paths.HistoryDirectory).Should().BeTrue();
        Directory.Exists(paths.SessionsDirectory).Should().BeTrue();
        Directory.Exists(paths.LogsDirectory).Should().BeTrue();
    }

    [Fact]
    public void CreateDefault_points_at_devcleaner_folder_under_local_application_data()
    {
        var paths = StoragePaths.CreateDefault();

        Path.GetFileName(paths.RootDirectory).Should().Be("DevCleaner");
        Path.IsPathRooted(paths.RootDirectory).Should().BeTrue();
        Path.GetFileName(paths.SettingsFilePath).Should().Be("settings.json");
    }
}

public sealed class JsonSettingsStoreTests
{
    [Fact]
    public void Load_returns_defaults_when_file_is_missing()
    {
        using var temp = new TempDirectory();
        var store = new JsonSettingsStore(temp.Combine("settings.json"), NullLogger.Instance);

        var settings = store.Load();

        settings.AgeThresholdDays.Should().Be(1095);
        settings.DefaultArchiveDirectory.Should().BeNull();
        settings.HistoryRetentionRuns.Should().Be(200);
        settings.ActiveProfileId.Should().BeNull();
        settings.HiddenBuiltInTemplateIds.Should().BeEmpty();
    }

    [Fact]
    public void Save_creates_directory_writes_camel_case_json_and_round_trips()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("nested", "settings.json");
        var store = new JsonSettingsStore(path, NullLogger.Instance);
        var settings = new UserSettings
        {
            AgeThresholdDays = 30,
            DefaultArchiveDirectory = @"C:\test\archive",
            HistoryRetentionRuns = 50,
            DiscoverySessionDirectory = @"D:\test\sessions",
            ActiveProfileId = "p1",
            HiddenBuiltInTemplateIds = ["java-eclipse"],
        };

        store.Save(settings);

        File.Exists(path).Should().BeTrue();
        File.ReadAllText(path).Should().Contain("\"ageThresholdDays\": 30");
        File.ReadAllText(path).Should().Contain("\"discoverySessionDirectory\": \"D:\\\\test\\\\sessions\"");
        File.ReadAllText(path).Should().Contain("\"hiddenBuiltInTemplateIds\": [");
        store.Load().Should().BeEquivalentTo(settings);
    }

    [Fact]
    public void Load_returns_defaults_when_file_is_malformed()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        File.WriteAllText(path, "{ not valid json");
        var store = new JsonSettingsStore(path, NullLogger.Instance);

        var settings = store.Load();

        settings.Should().Be(new UserSettings());
    }

    [Fact]
    public void Save_rejects_null_settings()
    {
        using var temp = new TempDirectory();
        var store = new JsonSettingsStore(temp.Combine("settings.json"), NullLogger.Instance);

        Action act = () => store.Save(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TrySave_reports_a_write_that_cannot_reach_the_file_and_keeps_the_previous_record()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        var store = new JsonSettingsStore(path, NullLogger.Instance);
        store.TrySave(new UserSettings { AgeThresholdDays = 30 }).Should().BeTrue();

        // The full drive of the reported case, without needing one: the staged move cannot replace the file.
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store.TrySave(new UserSettings { AgeThresholdDays = 90 })
                .Should().BeFalse("a write the file rejected must be reported, not only logged");
        }

        store.Load().AgeThresholdDays.Should().Be(30);
        File.ReadAllText(path).Should().Contain("\"ageThresholdDays\": 30");
        Directory.EnumerateFiles(temp.Path, "*.tmp").Should().BeEmpty();
        Action act = () => store.TrySave(null!);
        act.Should().Throw<ArgumentNullException>();
    }
}

public sealed class JsonProfileStoreTests
{
    [Fact]
    public void LoadProfiles_returns_empty_when_directory_is_missing()
    {
        using var temp = new TempDirectory();
        var store = new JsonProfileStore(temp.Combine("profiles"), NullLogger.Instance);

        store.LoadProfiles().Should().BeEmpty();
    }

    [Fact]
    public void SaveProfile_and_LoadProfiles_round_trip_all_fields()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("profiles");
        var store = new JsonProfileStore(directory, NullLogger.Instance);
        var profile = Profile("p1");

        store.SaveProfile(profile);

        File.Exists(Path.Combine(directory, "p1.json")).Should().BeTrue();
        var json = File.ReadAllText(Path.Combine(directory, "p1.json"));
        json.Should().Contain("\"allowPermanentDeletion\": true");
        json.Should().Contain("\"protectionLevel\": \"Paranoid\"");
        var loaded = store.LoadProfiles().Should().ContainSingle().Subject;
        loaded.Should().BeEquivalentTo(profile);
    }

    [Fact]
    public void LoadProfiles_defaults_missing_protection_level_to_balanced()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("profiles");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "legacy.json"),
            "{\"id\":\"legacy\",\"name\":\"Legacy profile\",\"roots\":[]}");
        var store = new JsonProfileStore(directory, NullLogger.Instance);

        var loaded = store.LoadProfiles().Should().ContainSingle().Subject;

        loaded.ProtectionLevel.Should().Be(ProtectionLevel.Balanced);
    }

    [Fact]
    public void LoadProfiles_ignores_malformed_files_and_orders_by_file_name()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("profiles");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "bad.json"), "{ broken");
        var store = new JsonProfileStore(directory, NullLogger.Instance);
        store.SaveProfile(Profile("p-b"));
        store.SaveProfile(Profile("p-a"));

        store.LoadProfiles().Select(profile => profile.Id).Should().Equal("p-a", "p-b");
    }

    [Fact]
    public void SaveProfile_sanitizes_identifier_into_safe_file_name()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("profiles");
        var store = new JsonProfileStore(directory, NullLogger.Instance);

        store.SaveProfile(Profile("p:bad/name"));

        File.Exists(Path.Combine(directory, "p_bad_name.json")).Should().BeTrue();
        store.LoadProfiles().Should().ContainSingle().Which.Id.Should().Be("p:bad/name");
    }

    [Fact]
    public void DeleteProfile_removes_file_and_ignores_missing_identifier()
    {
        using var temp = new TempDirectory();
        var store = new JsonProfileStore(temp.Combine("profiles"), NullLogger.Instance);
        store.SaveProfile(Profile("p1"));

        store.DeleteProfile("p1");
        store.DeleteProfile("p1");

        store.LoadProfiles().Should().BeEmpty();
    }

    [Fact]
    public void SaveProfile_rejects_null_profile()
    {
        using var temp = new TempDirectory();
        var store = new JsonProfileStore(temp.Combine("profiles"), NullLogger.Instance);

        Action act = () => store.SaveProfile(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    private static Profile Profile(string id)
    {
        return new Profile
        {
            Id = id,
            Name = "My profile",
            Roots = [new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = ["dotnet"] }],
            CustomRuleIds = ["rule-1"],
            Exclusions = [@"C:\test\root\keep"],
            ArchiveDirectory = @"C:\test\archive",
            AgeThresholdDays = 30,
            AllowPermanentDeletion = true,
            ProtectionLevel = ProtectionLevel.Paranoid,
        };
    }
}
