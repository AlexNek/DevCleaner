using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class GeneralSettingsViewModelTests
{
    [Fact]
    public void Load_copies_settings_into_text_fields_and_clears_status()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        vm.StatusMessage = "old";

        vm.Load(new UserSettings
        {
            AgeThresholdDays = 30,
            DefaultArchiveDirectory = @"D:\test\archive",
            HistoryRetentionRuns = 25,
            DiscoverySessionDirectory = @"D:\test\sessions",
        });

        vm.AgeThresholdDaysText.Should().Be("30");
        vm.DefaultArchiveDirectory.Should().Be(@"D:\test\archive");
        vm.HistoryRetentionRunsText.Should().Be("25");
        vm.DiscoverySessionDirectory.Should().Be(@"D:\test\sessions");
        vm.StatusMessage.Should().BeEmpty();

        vm.Load(new UserSettings { AgeThresholdDays = 0, DefaultArchiveDirectory = null, HistoryRetentionRuns = 200 });

        vm.AgeThresholdDaysText.Should().Be("0");
        vm.DefaultArchiveDirectory.Should().BeEmpty();
        vm.HistoryRetentionRunsText.Should().Be("200");
        vm.DiscoverySessionDirectory.Should().BeEmpty();
    }

    [Fact]
    public void BrowseArchive_uses_the_current_directory_as_initial_and_ignores_cancel()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        vm.Load(new UserSettings { DefaultArchiveDirectory = null });
        harness.Dialogs.FolderToPick = null;

        vm.BrowseArchiveCommand.Execute(null);

        harness.Dialogs.PickFolderInitials.Should().Equal((string?)null);
        vm.DefaultArchiveDirectory.Should().BeEmpty();

        harness.Dialogs.FolderToPick = @"D:\test\archive";
        vm.BrowseArchiveCommand.Execute(null);

        harness.Dialogs.PickFolderInitials.Should().Equal(null, null);
        vm.DefaultArchiveDirectory.Should().Be(@"D:\test\archive");

        harness.Dialogs.FolderToPick = null;
        vm.BrowseArchiveCommand.Execute(null);

        harness.Dialogs.PickFolderInitials.Should().Equal(null, null, @"D:\test\archive");
        vm.DefaultArchiveDirectory.Should().Be(@"D:\test\archive");
    }

    [Fact]
    public async Task Save_validates_age_retention_and_archive_before_persisting()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        vm.Load(new UserSettings { AgeThresholdDays = 30, HistoryRetentionRuns = 50, DefaultArchiveDirectory = null });
        vm.AgeThresholdDaysText = "abc";
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Age threshold must be a whole number of days (0 disables staleness).");

        vm.AgeThresholdDaysText = "-1";
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Age threshold must be a whole number of days (0 disables staleness).");

        vm.AgeThresholdDaysText = "0";
        vm.HistoryRetentionRunsText = "0";
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("History retention must be at least 1 run.");

        vm.HistoryRetentionRunsText = "abc";
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("History retention must be at least 1 run.");

        vm.HistoryRetentionRunsText = "10";
        vm.DefaultArchiveDirectory = "relative\\archive";
        await vm.SaveCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Default archive directory must be an absolute path.");
        harness.SettingsStore.SaveCalls.Should().Be(0);
    }

    [Fact]
    public async Task Save_persists_the_updated_settings_and_normalizes_the_archive_directory()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        var loaded = new UserSettings
        {
            AgeThresholdDays = 30,
            DefaultArchiveDirectory = null,
            HistoryRetentionRuns = 50,
            ActiveProfileId = "p1",
            HiddenBuiltInTemplateIds = ["java-eclipse"],
        };
        harness.SettingsStore.Settings = loaded;
        vm.Load(loaded);
        vm.AgeThresholdDaysText = " 45 ";
        vm.DefaultArchiveDirectory = " c:/test/archive ";
        vm.HistoryRetentionRunsText = " 25 ";

        await vm.SaveCommand.ExecuteAsync(null);

        harness.SettingsStore.SaveCalls.Should().Be(1);
        harness.SettingsStore.Settings.AgeThresholdDays.Should().Be(45);
        harness.SettingsStore.Settings.DefaultArchiveDirectory.Should().Be(@"c:\test\archive");
        harness.SettingsStore.Settings.HistoryRetentionRuns.Should().Be(25);
        harness.SettingsStore.Settings.ActiveProfileId.Should().Be("p1");
        harness.SettingsStore.Settings.HiddenBuiltInTemplateIds.Should().Equal("java-eclipse");
        vm.StatusMessage.Should().Be("Settings saved.");

        vm.DefaultArchiveDirectory = "   ";
        vm.AgeThresholdDaysText = "0";
        vm.HistoryRetentionRunsText = "10";

        await vm.SaveCommand.ExecuteAsync(null);

        harness.SettingsStore.SaveCalls.Should().Be(2);
        harness.SettingsStore.Settings.AgeThresholdDays.Should().Be(0);
        harness.SettingsStore.Settings.DefaultArchiveDirectory.Should().BeNull();
        harness.SettingsStore.Settings.HistoryRetentionRuns.Should().Be(10);
        harness.SettingsStore.Settings.ActiveProfileId.Should().Be("p1");
        vm.StatusMessage.Should().Be("Settings saved.");
    }

    [Fact]
    public void BrowseSessions_uses_the_current_directory_as_initial_and_ignores_cancel()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        vm.Load(new UserSettings { DiscoverySessionDirectory = null });
        harness.Dialogs.FolderToPick = null;

        vm.BrowseSessionsCommand.Execute(null);

        harness.Dialogs.PickFolderInitials.Should().Equal((string?)null);
        vm.DiscoverySessionDirectory.Should().BeEmpty();

        harness.Dialogs.FolderToPick = @"D:\test\sessions";
        vm.BrowseSessionsCommand.Execute(null);

        vm.DiscoverySessionDirectory.Should().Be(@"D:\test\sessions");

        harness.Dialogs.FolderToPick = null;
        vm.BrowseSessionsCommand.Execute(null);

        harness.Dialogs.PickFolderInitials.Should().Equal(null, null, @"D:\test\sessions");
        vm.DiscoverySessionDirectory.Should().Be(@"D:\test\sessions");
    }

    [Fact]
    public async Task Save_validates_and_persists_the_discovery_session_directory()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        vm.Load(new UserSettings { AgeThresholdDays = 30, HistoryRetentionRuns = 50 });
        vm.DiscoverySessionDirectory = "relative\\sessions";

        await vm.SaveCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Discovery session directory must be an absolute path.");
        harness.SettingsStore.SaveCalls.Should().Be(0);

        vm.DiscoverySessionDirectory = " d:/test/sessions ";
        await vm.SaveCommand.ExecuteAsync(null);

        harness.SettingsStore.SaveCalls.Should().Be(1);
        harness.SettingsStore.Settings.DiscoverySessionDirectory.Should().Be(@"d:\test\sessions");
        vm.StatusMessage.Should().Be("Settings saved.");

        vm.DiscoverySessionDirectory = "   ";
        await vm.SaveCommand.ExecuteAsync(null);

        harness.SettingsStore.SaveCalls.Should().Be(2);
        harness.SettingsStore.Settings.DiscoverySessionDirectory.Should().BeNull();
    }

    private sealed class Harness
    {
        public InMemorySettingsStore SettingsStore { get; } = new();

        public FakeDialogService Dialogs { get; } = new();

        public GeneralSettingsViewModel ViewModel { get; }

        public Harness()
        {
            ViewModel = new GeneralSettingsViewModel(new SettingsHandler(SettingsStore), Dialogs);
        }
    }
}
