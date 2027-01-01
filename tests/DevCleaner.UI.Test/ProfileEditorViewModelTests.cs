using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class ProfileEditorViewModelTests
{
    [Fact]
    public async Task Initialize_loads_profiles_and_activates_the_matching_profile()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        harness.ProfileStore.SaveProfile(Profile("p2", "Two", @"C:\test\two"));
        var activated = new List<Profile?>();
        harness.ViewModel.ActiveProfileChanged += profile => activated.Add(profile);

        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "P2" });

        harness.ViewModel.Profiles.Select(profile => profile.Id).Should().Equal("p1", "p2");
        harness.ViewModel.SelectedProfile!.Id.Should().Be("p2");
        harness.ViewModel.Fields.ProfileName.Should().Be("Two");
        harness.ViewModel.Fields.Roots.Select(root => root.Path).Should().Equal(@"C:\test\two");
        harness.ViewModel.Fields.CustomRuleToggles.Should().ContainSingle(toggle => toggle.IsEnabled);
        activated.Should().ContainSingle();
        activated[0]!.Id.Should().Be("p2");
    }

    [Fact]
    public async Task Initialize_falls_back_to_first_profile_when_active_id_is_missing()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        harness.ProfileStore.SaveProfile(Profile("p2", "Two", @"C:\test\two"));

        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "missing" });

        harness.ViewModel.SelectedProfile!.Id.Should().Be("p1");
        harness.ViewModel.Fields.ProfileName.Should().Be("One");
        harness.ViewModel.Fields.Roots.Select(root => root.Path).Should().Equal(@"C:\test\one");
    }

    [Fact]
    public async Task Initialize_creates_a_default_profile_when_store_is_empty()
    {
        var harness = new Harness();

        await harness.ViewModel.InitializeAsync(new UserSettings());

        harness.ProfileStore.SaveCalls.Should().Be(1);
        harness.ViewModel.Profiles.Should().ContainSingle();
        harness.ViewModel.Profiles[0].Name.Should().Be("Default");
        harness.ViewModel.Profiles[0].Id.Should().NotBeNullOrWhiteSpace();
        harness.ViewModel.SelectedProfile.Should().BeSameAs(harness.ViewModel.Profiles[0]);
        harness.ViewModel.Fields.ProfileName.Should().Be("Default");
        harness.ViewModel.Fields.Roots.Should().BeEmpty();
    }

    [Fact]
    public async Task EditProfile_opens_the_profile_editor_for_the_loaded_profile()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });

        harness.ViewModel.EditProfileCommand.Execute(null);

        harness.Dialogs.ProfileEditorWindows.Should().ContainSingle().Which.Should().BeSameAs(harness.ViewModel);
    }

    [Fact]
    public void EditProfile_does_nothing_without_a_loaded_profile()
    {
        var harness = new Harness();

        harness.ViewModel.EditProfileCommand.Execute(null);

        harness.Dialogs.ProfileEditorWindows.Should().BeEmpty();
        harness.ViewModel.Fields.StatusMessage.Should().Be("No profile selected.");
    }

    [Fact]
    public async Task SaveCurrent_persists_replaces_the_list_entry_and_raises_events()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        var saved = new List<Profile?>();
        harness.ViewModel.ActiveProfileChanged += profile => saved.Add(profile);
        harness.ViewModel.Fields.ProfileName = "Renamed";
        harness.ViewModel.Fields.AgeThresholdDaysText = "15";

        var result = await harness.ViewModel.SaveCurrentAsync();

        result.Should().NotBeNull();
        result!.Id.Should().Be("p1");
        result.Name.Should().Be("Renamed");
        result.AgeThresholdDays.Should().Be(15);
        harness.ProfileStore.SaveCalls.Should().Be(2);
        harness.ProfileStore.SavedProfiles.Should().HaveCount(2);
        harness.ProfileStore.SavedProfiles[1].Should().BeSameAs(result);
        harness.ViewModel.Profiles.Should().ContainSingle();
        harness.ViewModel.Profiles[0].Should().BeSameAs(result);
        harness.ViewModel.SelectedProfile.Should().BeSameAs(result);
        harness.ViewModel.Fields.StatusMessage.Should().Be("Saved profile 'Renamed'.");
        saved.Should().ContainSingle();
        saved[0].Should().BeSameAs(result);
    }

    [Fact]
    public async Task SaveCurrent_returns_null_when_no_profile_is_loaded()
    {
        var harness = new Harness();

        harness.ViewModel.CurrentProfile().Should().BeNull();
        (await harness.ViewModel.SaveCurrentAsync()).Should().BeNull();
        harness.ViewModel.Fields.StatusMessage.Should().Be("No profile selected.");

        harness.ViewModel.Fields.StatusMessage = string.Empty;
        await harness.ViewModel.SaveProfileCommand.ExecuteAsync(null);

        harness.ProfileStore.SaveCalls.Should().Be(0);
        harness.ViewModel.Fields.StatusMessage.Should().Be("No profile selected.");
    }

    [Fact]
    public async Task SaveProfile_persists_and_requests_close_only_when_the_save_succeeds()
    {
        var harness = new Harness();
        var closeRequests = 0;
        harness.ViewModel.CloseRequested += () => closeRequests++;

        await harness.ViewModel.SaveProfileCommand.ExecuteAsync(null);

        closeRequests.Should().Be(0);
        harness.ProfileStore.SaveCalls.Should().Be(0);

        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        harness.ViewModel.Fields.ProfileName = "Renamed";

        await harness.ViewModel.SaveProfileCommand.ExecuteAsync(null);

        closeRequests.Should().Be(1);
        harness.ProfileStore.SavedProfiles[^1].Name.Should().Be("Renamed");
    }

    [Fact]
    public async Task A_save_started_during_a_pending_switch_lands_after_it_and_keeps_the_new_selection()
    {
        GatedProfileStore? gate = null;
        var harness = new Harness(wrapProfiles: store => gate = new GatedProfileStore(store));
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        harness.ProfileStore.SaveProfile(Profile("p2", "Two", @"C:\test\two"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        gate!.Armed = true;

        // The switch to p2 starts persisting p1 and is held inside that write; the save is issued while it runs.
        // Queued behind the switch, the save must not come back over the newly activated profile the way an
        // unserialized one did — capturing its record back as loaded and selected.
        harness.ViewModel.SelectedProfile = harness.ViewModel.Profiles[1];
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the selection transition must be inside the profile write");

        var save = harness.ViewModel.SaveCurrentAsync();
        save.IsCompleted.Should().BeFalse("the save is serialized behind the held transition");
        gate.Release.Set();
        await Task.WhenAll(harness.ViewModel.PendingProfileSync, save);

        harness.ViewModel.SelectedProfile!.Id.Should().Be("p2", "an older save may not replace a newly activated profile");
        harness.ViewModel.Fields.ProfileName.Should().Be("Two");
    }

    [Fact]
    public async Task A_switch_back_to_the_profile_already_loaded_keeps_the_fields_that_persist_wrote()
    {
        GatedProfileStore? gate = null;
        var harness = new Harness(wrapProfiles: store => gate = new GatedProfileStore(store));
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        harness.ProfileStore.SaveProfile(Profile("p2", "Two", @"C:\test\two"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        gate!.Armed = true;

        // The user undoes a switch while its write is still held and renames the profile they came back to. The
        // queued switch is therefore for the record that is already loaded: it has to keep the fields its own
        // persist just wrote instead of reloading the entry as it looked when the selection changed.
        harness.ViewModel.SelectedProfile = harness.ViewModel.Profiles[1];
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the switch away must be inside the profile write");
        harness.ViewModel.SelectedProfile = harness.ViewModel.Profiles[0];
        harness.ViewModel.Fields.ProfileName = "Renamed";
        gate.Release.Set();
        await harness.ViewModel.PendingProfileSync;

        harness.ViewModel.SelectedProfile!.Id.Should().Be("p1");
        harness.ProfileStore.SavedProfiles[^1].Name.Should().Be("Renamed", "the undone switch persisted the record it came back to");
        harness.ViewModel.Fields.ProfileName.Should().Be("Renamed",
            "a switch to the profile already loaded may not reload the captured entry over the fields that write just landed");
    }

    [Fact]
    public async Task Selecting_another_profile_persists_the_loaded_one_and_loads_the_new_fields()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        harness.ProfileStore.SaveProfile(Profile("p2", "Two", @"C:\test\two"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        var activated = new List<Profile?>();
        harness.ViewModel.ActiveProfileChanged += profile => activated.Add(profile);
        harness.ViewModel.Fields.ProfileName = "One edited";

        harness.ViewModel.SelectedProfile = harness.ViewModel.Profiles[1];
        await harness.ViewModel.PendingProfileSync;

        harness.ProfileStore.SaveCalls.Should().Be(3);
        harness.ProfileStore.SavedProfiles.Should().HaveCount(3);
        harness.ProfileStore.SavedProfiles[2].Id.Should().Be("p1");
        harness.ProfileStore.SavedProfiles[2].Name.Should().Be("One edited");
        harness.ViewModel.Fields.ProfileName.Should().Be("Two");
        harness.ViewModel.Fields.Roots.Select(root => root.Path).Should().Equal(@"C:\test\two");
        activated.Should().ContainSingle();
        activated[0]!.Id.Should().Be("p2");

        harness.ViewModel.SelectedProfile = null;
        activated.Should().ContainSingle();
        harness.ProfileStore.SaveCalls.Should().Be(3);
    }

    [Fact]
    public async Task AddRoot_uses_the_picked_folder_and_RemoveRoot_updates_status()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });

        harness.Dialogs.FolderToPick = null;
        await harness.ViewModel.AddRootCommand.ExecuteAsync(null);
        harness.ViewModel.Fields.Roots.Should().HaveCount(1);

        harness.Dialogs.FolderToPick = @"C:\test\extra";
        await harness.ViewModel.AddRootCommand.ExecuteAsync(null);
        harness.ViewModel.Fields.Roots.Should().HaveCount(2);
        harness.ViewModel.Fields.Roots[1].Path.Should().Be(@"C:\test\extra");
        harness.ViewModel.Fields.StatusMessage.Should().Be(
            @"Added root 'C:\test\extra'. Built-in templates are detected automatically; user templates can be enabled if needed.");
        harness.ProfileStore.SaveCalls.Should().Be(2);
        harness.ProfileStore.SavedProfiles[1].Roots.Select(root => root.Path).Should().Equal(@"C:\test\one", @"C:\test\extra");
        harness.ViewModel.SelectedProfile.Should().BeSameAs(harness.ProfileStore.SavedProfiles[1]);

        await harness.ViewModel.RemoveRootCommand.ExecuteAsync(harness.ViewModel.Fields.Roots[1]);
        harness.ViewModel.Fields.Roots.Should().ContainSingle();
        harness.ViewModel.Fields.StatusMessage.Should().Be(@"Removed root 'C:\test\extra' from the profile.");
        harness.ProfileStore.SaveCalls.Should().Be(3);
        harness.ProfileStore.SavedProfiles[2].Roots.Select(root => root.Path).Should().Equal(@"C:\test\one");
        harness.ViewModel.SelectedProfile.Should().BeSameAs(harness.ProfileStore.SavedProfiles[2]);

        await harness.ViewModel.RemoveRootCommand.ExecuteAsync(null);
        harness.ViewModel.Fields.Roots.Should().ContainSingle();
        harness.ViewModel.Fields.StatusMessage.Should().Be(@"Removed root 'C:\test\extra' from the profile.");
        harness.ProfileStore.SaveCalls.Should().Be(3);
    }

    [Fact]
    public async Task BrowseArchive_passes_the_current_value_and_updates_on_pick()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });

        harness.Dialogs.FolderToPick = null;
        harness.ViewModel.BrowseArchiveCommand.Execute(null);
        harness.Dialogs.PickFolderInitials.Should().Equal((string?)null);
        harness.ViewModel.Fields.ArchiveDirectory.Should().BeEmpty();

        harness.Dialogs.FolderToPick = @"D:\test\archive";
        harness.ViewModel.BrowseArchiveCommand.Execute(null);
        harness.Dialogs.PickFolderInitials.Should().Equal(null, null);
        harness.ViewModel.Fields.ArchiveDirectory.Should().Be(@"D:\test\archive");

        harness.Dialogs.FolderToPick = null;
        harness.ViewModel.BrowseArchiveCommand.Execute(null);
        harness.Dialogs.PickFolderInitials.Should().Equal(null, null, @"D:\test\archive");
        harness.ViewModel.Fields.ArchiveDirectory.Should().Be(@"D:\test\archive");
    }

    [Fact]
    public async Task NewProfile_persists_the_loaded_profile_and_activates_the_new_one()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        var activated = new List<Profile?>();
        harness.ViewModel.ActiveProfileChanged += profile => activated.Add(profile);
        harness.ViewModel.Fields.ProfileName = "Edited";

        await harness.ViewModel.NewProfileCommand.ExecuteAsync(null);

        harness.ProfileStore.SaveCalls.Should().Be(3);
        harness.ProfileStore.SavedProfiles[1].Id.Should().Be("p1");
        harness.ProfileStore.SavedProfiles[1].Name.Should().Be("Edited");
        harness.ProfileStore.SavedProfiles[2].Name.Should().Be("New profile");
        harness.ViewModel.Profiles.Should().HaveCount(2);
        harness.ViewModel.SelectedProfile.Should().BeSameAs(harness.ViewModel.Profiles[1]);
        harness.ViewModel.Profiles[1].Name.Should().Be("New profile");
        harness.ViewModel.Fields.ProfileName.Should().Be("New profile");
        harness.ViewModel.Fields.Roots.Should().BeEmpty();
        harness.ViewModel.Fields.StatusMessage.Should().Be("Created a new profile. Add roots and templates, then save.");
        activated.Should().ContainSingle();
        activated[0].Should().BeSameAs(harness.ViewModel.Profiles[1]);
    }

    [Fact]
    public async Task DeleteProfile_cancels_when_declined_and_creates_a_default_when_store_becomes_empty()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        harness.ProfileStore.SaveProfile(Profile("p2", "Two", @"C:\test\two"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        var activated = new List<Profile?>();
        harness.ViewModel.ActiveProfileChanged += profile => activated.Add(profile);

        harness.Dialogs.ConfirmResult = false;
        await harness.ViewModel.DeleteProfileCommand.ExecuteAsync(null);

        harness.Dialogs.Confirmations.Should().ContainSingle();
        harness.Dialogs.Confirmations[0].Title.Should().Be("Delete profile");
        harness.Dialogs.Confirmations[0].Message.Should().Be("Delete profile 'One'? This cannot be undone.");
        harness.ViewModel.Profiles.Should().HaveCount(2);
        harness.ProfileStore.SaveCalls.Should().Be(2);

        harness.Dialogs.ConfirmResult = true;
        await harness.ViewModel.DeleteProfileCommand.ExecuteAsync(null);

        harness.Dialogs.Confirmations.Should().HaveCount(2);
        harness.ViewModel.Profiles.Should().ContainSingle();
        harness.ViewModel.Profiles[0].Id.Should().Be("p2");
        harness.ViewModel.SelectedProfile!.Id.Should().Be("p2");
        harness.ViewModel.Fields.ProfileName.Should().Be("Two");
        harness.ViewModel.Fields.StatusMessage.Should().Be("Deleted profile 'One'.");
        harness.ProfileStore.Profiles.Select(profile => profile.Id).Should().Equal("p2");
        activated.Should().ContainSingle();
        activated[0]!.Id.Should().Be("p2");

        await harness.ViewModel.DeleteProfileCommand.ExecuteAsync(null);

        harness.Dialogs.Confirmations.Should().HaveCount(3);
        harness.Dialogs.Confirmations[2].Message.Should().Be("Delete profile 'Two'? This cannot be undone.");
        harness.ProfileStore.SaveCalls.Should().Be(3);
        harness.ViewModel.Profiles.Should().ContainSingle();
        harness.ViewModel.Profiles[0].Name.Should().Be("Default");
        harness.ViewModel.SelectedProfile.Should().BeSameAs(harness.ViewModel.Profiles[0]);
        harness.ViewModel.Fields.ProfileName.Should().Be("Default");
        harness.ViewModel.Fields.StatusMessage.Should().Be("Deleted profile 'Two'.");
        harness.ProfileStore.Profiles.Should().ContainSingle(profile => profile.Name == "Default");
        activated.Should().HaveCount(2);
        activated[1]!.Name.Should().Be("Default");
    }

    [Fact]
    public async Task DeleteProfile_does_nothing_without_a_selected_profile()
    {
        var harness = new Harness();

        await harness.ViewModel.DeleteProfileCommand.ExecuteAsync(null);

        harness.Dialogs.Confirmations.Should().BeEmpty();
        harness.ViewModel.Profiles.Should().BeEmpty();
    }

    [Fact]
    public async Task ApplyExternalProfile_replaces_the_entry_selects_it_and_updates_exclusions()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        var activated = new List<Profile?>();
        harness.ViewModel.ActiveProfileChanged += profile => activated.Add(profile);
        var external = harness.ProfileStore.Profiles[0] with
        {
            Exclusions = [@"C:\test\one\keep"],
        };

        harness.ViewModel.ApplyExternalProfile(external);

        harness.ViewModel.Profiles[0].Should().BeSameAs(external);
        harness.ViewModel.SelectedProfile.Should().BeSameAs(external);
        harness.ViewModel.Fields.ExclusionsText.Should().Be(@"C:\test\one\keep");
        harness.ViewModel.Fields.ProfileName.Should().Be("One");
        activated.Should().BeEmpty();
        harness.ProfileStore.SaveCalls.Should().Be(1);
    }

    [Fact]
    public void ApplyExternalProfile_rejects_null()
    {
        var harness = new Harness();

        var act = () => harness.ViewModel.ApplyExternalProfile(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task RefreshRules_reloads_templates_and_rules_preserving_selection()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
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

        await harness.ViewModel.RefreshRulesAsync();

        harness.ViewModel.Fields.Roots[0].Templates.Select(template => template.TemplateId).Should()
            .Equal("user-b", "user-a");
        harness.ViewModel.Fields.Roots[0].EnabledTemplateIds.Should().BeEmpty();
        harness.ViewModel.Fields.CustomRuleToggles.Select(toggle => toggle.RuleId).Should().Equal("rule-1", "rule-2");
        harness.ViewModel.Fields.CustomRuleToggles[0].IsEnabled.Should().BeTrue();
        harness.ViewModel.Fields.CustomRuleToggles[1].IsEnabled.Should().BeFalse();

        harness.ViewModel.Fields.CustomRuleToggles[0].IsEnabled = false;
        await harness.ViewModel.RefreshRulesAsync();

        harness.ViewModel.Fields.CustomRuleToggles[0].IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Initialize_and_RefreshRules_list_only_user_templates_regardless_of_hidden_built_ins()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        var settings = new UserSettings
        {
            ActiveProfileId = "p1",
            HiddenBuiltInTemplateIds = ["javascript-typescript"],
        };

        await harness.ViewModel.InitializeAsync(settings);

        harness.ViewModel.Fields.Roots[0].Templates.Select(template => template.TemplateId).Should().Equal("user-a");
        harness.ViewModel.Fields.Roots[0].EnabledTemplateIds.Should().BeEmpty();

        await harness.ViewModel.RefreshRulesAsync();

        harness.ViewModel.Fields.Roots[0].Templates.Select(template => template.TemplateId).Should().Equal("user-a");
    }

    [Fact]
    public async Task AgeThresholdChanged_is_forwarded_from_the_fields()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        var changes = 0;
        harness.ViewModel.AgeThresholdChanged += () => changes++;

        harness.ViewModel.Fields.AgeThresholdDaysText = "15";
        changes.Should().Be(1);

        harness.ViewModel.Fields.LoadProfile(Profile("p1", "One", @"C:\test\one") with { AgeThresholdDays = 20 });
        changes.Should().Be(1);

        harness.ViewModel.Fields.AgeThresholdDaysText = "21";
        changes.Should().Be(2);
    }

    [Fact]
    public async Task CurrentProfile_and_ParseAgeThresholdDays_reflect_the_field_values()
    {
        var harness = new Harness();
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });

        harness.ViewModel.ParseAgeThresholdDays().Should().BeNull();
        harness.ViewModel.Fields.ProfileName = "Edited";
        var current = harness.ViewModel.CurrentProfile();
        current.Should().NotBeNull();
        current!.Id.Should().Be("p1");
        current.Name.Should().Be("Edited");
        current.AgeThresholdDays.Should().BeNull();

        harness.ViewModel.Fields.AgeThresholdDaysText = "42";

        harness.ViewModel.ParseAgeThresholdDays().Should().Be(42);
        harness.ViewModel.CurrentProfile()!.AgeThresholdDays.Should().Be(42);
    }

    [Fact]
    public async Task A_save_held_before_a_switch_lands_without_replacing_the_new_selection()
    {
        GatedProfileStore? gate = null;
        var harness = new Harness(wrapProfiles: store => gate = new GatedProfileStore(store));
        harness.ProfileStore.SaveProfile(Profile("p1", "One", @"C:\test\one"));
        harness.ProfileStore.SaveProfile(Profile("p2", "Two", @"C:\test\two"));
        await harness.ViewModel.InitializeAsync(new UserSettings { ActiveProfileId = "p1" });
        gate!.Armed = true;

        // The save is issued first and held inside its write; then the user selects another profile, queueing the
        // transition behind the save. When the save lands it must not pull the ComboBox back to the row the user
        // just left, and the transition that follows must still finish loading the newly selected profile.
        var save = harness.ViewModel.SaveCurrentAsync();
        gate.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the save must be held inside its profile write");
        harness.ViewModel.SelectedProfile = harness.ViewModel.Profiles[1];

        gate.Release.Set();
        await Task.WhenAll(save, harness.ViewModel.PendingProfileSync);

        harness.ViewModel.SelectedProfile!.Id.Should().Be("p2",
            "an older save landing after the click may not replace the newly selected profile");
        harness.ViewModel.Fields.ProfileName.Should().Be("Two",
            "the winning transition must finish loading the newly selected profile's fields");
    }

    private static Profile Profile(string id, string name, string rootPath)
    {
        return new Profile
        {
            Id = id,
            Name = name,
            Roots = [new RootConfiguration { Path = rootPath, EnabledTemplateIds = ["dotnet"] }],
            CustomRuleIds = ["rule-1"],
        };
    }

    /// <summary>
    /// Wraps a profile store and holds the first armed write on a pool thread until the test releases it, so a
    /// fact controls what the catalog does while a persist is still in flight.
    /// </summary>
    private sealed class GatedProfileStore : IProfileStore
    {
        private readonly IProfileStore _inner;
        private int _held;

        public GatedProfileStore(IProfileStore inner) => _inner = inner;

        public bool Armed { get; set; }

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        public IReadOnlyList<Profile> LoadProfiles() => _inner.LoadProfiles();

        public void SaveProfile(Profile profile)
        {
            if (Armed && Interlocked.Exchange(ref _held, 1) == 0)
            {
                Entered.Set();
                Release.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue(
                    "the test must release the held profile write; continuing on a timeout would run the persist unheld and skip the overlap the fact exercises");
            }

            _inner.SaveProfile(profile);
        }

        public void DeleteProfile(string profileId) => _inner.DeleteProfile(profileId);
    }

    private sealed class Harness
    {
        public InMemoryRuleStore Rules { get; } = InMemoryRuleStore.WithDotnetAndRules();

        public InMemoryProfileStore ProfileStore { get; } = new();

        public FakeDialogService Dialogs { get; } = new();

        public ProfileEditorViewModel ViewModel { get; }

        public Harness(Func<IProfileStore, IProfileStore>? wrapProfiles = null)
        {
            ViewModel = new ProfileEditorViewModel(
                new ProfileHandler(wrapProfiles?.Invoke(ProfileStore) ?? ProfileStore),
                new RuleAuthoringHandler(Rules),
                Dialogs,
                new SessionSaveQueue(
                    new ScanSessionHandler(new InMemoryScanSessionStore(), new FakeClock()),
                    NullLogger.Instance));
        }
    }
}
