using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class TemplateVisibilityViewModelTests
{
    [Fact]
    public async Task Load_lists_built_in_templates_alphabetically_and_all_visible_by_default()
    {
        var harness = new Harness();
        harness.ViewModel.StatusMessage = "old";
        await harness.ViewModel.LoadAsync(new UserSettings());

        harness.ViewModel.Templates.Select(item => item.TemplateId).Should().Equal("dotnet", "javascript-typescript");
        harness.ViewModel.Templates.Select(item => item.Name).Should().Equal(".NET / C#", "JavaScript / TypeScript");
        harness.ViewModel.Templates.Should().OnlyContain(item => item.IsVisible);
        harness.ViewModel.StatusMessage.Should().BeEmpty();
    }

    [Fact]
    public async Task Load_applies_hidden_ids_case_insensitively()
    {
        var harness = new Harness();

        await harness.ViewModel.LoadAsync(new UserSettings { HiddenBuiltInTemplateIds = ["JAVASCRIPT-TYPESCRIPT"] });

        harness.ViewModel.Templates[0].IsVisible.Should().BeTrue();
        harness.ViewModel.Templates[1].IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task ShowAll_and_HideAll_toggle_every_item()
    {
        var harness = new Harness();
        await harness.ViewModel.LoadAsync(new UserSettings());

        harness.ViewModel.HideAllCommand.Execute(null);
        harness.ViewModel.Templates.Should().OnlyContain(item => !item.IsVisible);

        harness.ViewModel.ShowAllCommand.Execute(null);
        harness.ViewModel.Templates.Should().OnlyContain(item => item.IsVisible);
    }

    [Fact]
    public async Task Save_persists_hidden_ids_over_the_latest_settings_and_clears_when_all_visible()
    {
        var harness = new Harness();
        harness.SettingsStore.Settings = new UserSettings { AgeThresholdDays = 30, ActiveProfileId = "p1" };
        await harness.ViewModel.LoadAsync(harness.SettingsStore.Settings);
        harness.ViewModel.Templates.Single(item => item.TemplateId == "javascript-typescript").IsVisible = false;

        await harness.ViewModel.SaveCommand.ExecuteAsync(null);

        harness.SettingsStore.SaveCalls.Should().Be(1);
        harness.SettingsStore.Settings.HiddenBuiltInTemplateIds.Should().Equal("javascript-typescript");
        harness.SettingsStore.Settings.AgeThresholdDays.Should().Be(30);
        harness.SettingsStore.Settings.ActiveProfileId.Should().Be("p1");
        harness.ViewModel.StatusMessage.Should().Be("Saved visible templates; 1 built-in template(s) hidden.");

        harness.ViewModel.ShowAllCommand.Execute(null);
        await harness.ViewModel.SaveCommand.ExecuteAsync(null);

        harness.SettingsStore.SaveCalls.Should().Be(2);
        harness.SettingsStore.Settings.HiddenBuiltInTemplateIds.Should().BeEmpty();
        harness.ViewModel.StatusMessage.Should().Be("All built-in templates are visible.");
    }

    [Fact]
    public async Task Hidden_template_is_saved_over_general_settings_saved_after_visibility()
    {
        var harness = new Harness();
        var settingsStore = harness.SettingsStore;
        var general = new GeneralSettingsViewModel(new SettingsHandler(settingsStore), new FakeDialogService());
        settingsStore.Settings = new UserSettings { AgeThresholdDays = 30, HiddenBuiltInTemplateIds = ["dotnet"] };
        general.Load(settingsStore.Settings);
        general.AgeThresholdDaysText = "45";

        await general.SaveCommand.ExecuteAsync(null);

        settingsStore.Settings.AgeThresholdDays.Should().Be(45);
        settingsStore.Settings.HiddenBuiltInTemplateIds.Should().Equal("dotnet");
    }

    private sealed class Harness
    {
        public InMemoryRuleStore Rules { get; } = InMemoryRuleStore.WithDotnetAndRules();

        public InMemorySettingsStore SettingsStore { get; } = new();

        public TemplateVisibilityViewModel ViewModel { get; }

        public Harness()
        {
            ViewModel = new TemplateVisibilityViewModel(
                new RuleAuthoringHandler(Rules),
                new SettingsHandler(SettingsStore));
        }
    }
}
