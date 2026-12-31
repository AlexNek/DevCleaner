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
}
