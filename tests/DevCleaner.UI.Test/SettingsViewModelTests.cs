using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class SettingsViewModelTests
{
    [Fact]
    public async Task Load_forwards_to_general_visibility_templates_and_custom_rules()
    {
        var rules = InMemoryRuleStore.WithDotnetAndRules();
        var settingsStore = new InMemorySettingsStore();
        var dialogs = new FakeDialogService();
        var ruleAuthoring = new RuleAuthoringHandler(rules);
        var settingsHandler = new SettingsHandler(settingsStore);
        var general = new GeneralSettingsViewModel(settingsHandler, dialogs);
        var visibility = new TemplateVisibilityViewModel(ruleAuthoring, settingsHandler);
        var templates = new TemplateEditorViewModel(ruleAuthoring, dialogs);
        var customRules = new CustomRuleEditorViewModel(ruleAuthoring, dialogs);
        var vm = new SettingsViewModel(general, visibility, templates, customRules);

        await vm.LoadAsync(new UserSettings
        {
            AgeThresholdDays = 30,
            DefaultArchiveDirectory = @"D:\test\archive",
            HistoryRetentionRuns = 25,
            HiddenBuiltInTemplateIds = ["javascript-typescript"],
        });

        vm.General.Should().BeSameAs(general);
        vm.Visibility.Should().BeSameAs(visibility);
        vm.Templates.Should().BeSameAs(templates);
        vm.CustomRules.Should().BeSameAs(customRules);
        vm.General.AgeThresholdDaysText.Should().Be("30");
        vm.General.DefaultArchiveDirectory.Should().Be(@"D:\test\archive");
        vm.General.HistoryRetentionRunsText.Should().Be("25");
        vm.Visibility.Templates.Select(item => item.TemplateId).Should().Equal("dotnet", "javascript-typescript");
        vm.Visibility.Templates[0].IsVisible.Should().BeTrue();
        vm.Visibility.Templates[1].IsVisible.Should().BeFalse();
        vm.Templates.Templates.Should().HaveCount(3);
        vm.Templates.SelectedTemplate!.Template.Id.Should().Be("dotnet");
        vm.CustomRules.Rules.Should().ContainSingle();
        vm.CustomRules.SelectedRule!.Rule.Id.Should().Be("rule-1");
    }

    /// <summary>
    /// Each tab changes different fields of the one settings record, so the two read-modify-writes must not both
    /// start from the pre-save record — that is the reported case of saving General and then, while that save is
    /// still off-thread, saving Visible Templates, and the stored retention returning to its old value
    /// (refactors/05 pass 9, <c>reviews/r05/review.md</c> E16).
    /// </summary>
    [Fact]
    public async Task Saving_two_tabs_while_the_first_is_pending_keeps_both_settings_changes()
    {
        var store = new GatedSettingsStore { Armed = true };
        store.Settings = new UserSettings
        {
            AgeThresholdDays = 30,
            HistoryRetentionRuns = 25,
        };
        var settingsHandler = new SettingsHandler(store);
        var general = new GeneralSettingsViewModel(settingsHandler, new FakeDialogService());
        var visibility = new TemplateVisibilityViewModel(
            new RuleAuthoringHandler(InMemoryRuleStore.WithDotnetAndRules()), settingsHandler);
        general.Load(store.Settings);
        general.HistoryRetentionRunsText = "20";
        await visibility.LoadAsync(store.Settings);
        visibility.Templates.Single(item => item.TemplateId == "dotnet").IsVisible = false;

        var generalRun = general.SaveCommand.ExecuteAsync(null);
        store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the tab's write must be inside the gate");

        // Both buttons live in the same modal window, so the second save is issued while the first is off-thread.
        var visibilityRun = visibility.SaveCommand.ExecuteAsync(null);
        // Scheduling control, not a snapshot check: give the second save's worker a bounded window to reach the
        // store while the first read is still held. An unserialised handler issues that read within microseconds
        // of the pool picking the work up, so a hit on this signal proves the lost-update race; the immediate
        // LoadCount read below could otherwise pass simply because the second worker had not been scheduled yet.
        store.OverlapEntered.Wait(TimeSpan.FromMilliseconds(500)).Should().BeFalse(
            "the second save must wait for the first writer's chain slot instead of reading alongside the held read");
        // Chained-writer check: while the first save still owns the handler's ordered writer, the second cannot
        // begin its own read. Without serialization the second reads the pre-change record here and its write
        // silently drops the first's — a lost update the eventual value assertions would otherwise miss.
        store.LoadCount.Should().Be(1, "the second save may not read while the first still owns the writer chain");
        store.Release.Set();
        await Task.WhenAll(generalRun, visibilityRun);

        // Naming the stored record in the failure message, because a lost update shows up as one tab's field
        // silently back at its old value rather than as an error.
        store.SaveCalls.Should().Be(2, $"stored record: retention {store.Settings.HistoryRetentionRuns}, hidden [{string.Join(",", store.Settings.HiddenBuiltInTemplateIds)}]");
        store.Settings.HistoryRetentionRuns.Should().Be(20);
        store.Settings.HiddenBuiltInTemplateIds.Should().Equal("dotnet");
        general.StatusMessage.Should().Be("Settings saved.");
        visibility.StatusMessage.Should().Be("Saved visible templates; 1 built-in template(s) hidden.");
    }

    /// <summary>
    /// Settings store that holds the first armed read on a pool thread until the test releases it, so a test can
    /// observe a save that is between its read and its write (refactors/05 pass 9).
    /// </summary>
    private sealed class GatedSettingsStore : ISettingsStore
    {
        private readonly InMemorySettingsStore _inner = new();
        private int _held;
        private int _loadCount;

        public UserSettings Settings
        {
            get => _inner.Settings;
            set => _inner.Settings = value;
        }

        public int SaveCalls => _inner.SaveCalls;

        /// <summary>How many reads have entered <see cref="Load"/>, including one currently parked in the gate.</summary>
        public int LoadCount => Volatile.Read(ref _loadCount);

        public bool Armed { get; set; }

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        /// <summary>Set the instant a read arrives while the first one is still held — the overlap a serialized writer never allows.</summary>
        public ManualResetEventSlim OverlapEntered { get; } = new(false);

        public UserSettings Load()
        {
            Interlocked.Increment(ref _loadCount);
            // Capture the record BEFORE pausing: the held caller has to see the store as it stood when the gate
            // armed, not as it may have been re-written while it waited. Returning a fresh read after the pause
            // would let the assertion "both changes survive" pass even if the writer never serialised them.
            var captured = _inner.Load();
            if (Armed && Interlocked.Exchange(ref _held, 1) == 0)
            {
                Entered.Set();
                // Fail on a missed release rather than falling through with the pause silently skipped: a
                // synchronization that never resolves is itself a test bug, and a passing assertion downstream
                // would hide it.
                Release.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the test must release the gate before its own window closes");
            }
            else if (!Release.IsSet)
            {
                // A second read overlapping the one still parked in the gate: the chained writer must keep this
                // from ever happening, and the test watches the signal to know its witness was in play.
                OverlapEntered.Set();
            }

            return captured;
        }

        public void Save(UserSettings settings) => _inner.Save(settings);
    }
}
