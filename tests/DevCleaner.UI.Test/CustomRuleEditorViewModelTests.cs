using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class CustomRuleEditorViewModelTests
{
    [Fact]
    public async Task Load_populates_rules_selects_the_first_and_shows_fields()
    {
        var vm = await CreateLoadedAsync();

        vm.Rules.Should().ContainSingle();
        vm.Rules[0].DisplayName.Should().Be("Rule 1");
        vm.SelectedRule.Should().BeSameAs(vm.Rules[0]);
        vm.HasSelectedRule.Should().BeTrue();
        vm.ScopeOptions.Should().BeSameAs(ScopeOption.All);
        vm.Name.Should().Be("Rule 1");
        vm.Description.Should().Be("Custom rule description.");
        vm.DirectoryName.Should().Be("cache");
        vm.RelativePathPattern.Should().BeEmpty();
        vm.RequiredProjectMarkersText.Should().Be("package.json");
        vm.Scope.Should().Be(TemplateScope.DirectProjectChild);
        vm.ExcludedNamesText.Should().BeEmpty();
        vm.ExcludedPathsText.Should().BeEmpty();
        vm.Warning.Should().Be("Custom rule warning.");
    }

    [Fact]
    public async Task Selecting_null_clears_fields_and_HasSelectedRule()
    {
        var vm = await CreateLoadedAsync();

        vm.SelectedRule = null;

        vm.HasSelectedRule.Should().BeFalse();
        vm.Name.Should().BeEmpty();
        vm.Description.Should().BeEmpty();
        vm.DirectoryName.Should().BeEmpty();
        vm.RelativePathPattern.Should().BeEmpty();
        vm.RequiredProjectMarkersText.Should().BeEmpty();
        vm.Scope.Should().Be(TemplateScope.DirectProjectChild);
        vm.ExcludedNamesText.Should().BeEmpty();
        vm.ExcludedPathsText.Should().BeEmpty();
        vm.Warning.Should().BeEmpty();
    }

    [Fact]
    public async Task Load_preserves_the_selected_rule_and_falls_back_to_the_first()
    {
        var harness = new Harness();
        harness.Rules.CustomRules.Add(Rule("rule-2", "Rule 2", "temp"));
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.SelectedRule = vm.Rules[1];

        await vm.LoadAsync();

        vm.SelectedRule!.Rule.Id.Should().Be("rule-2");
        vm.Name.Should().Be("Rule 2");
        vm.DirectoryName.Should().Be("temp");

        harness.Rules.CustomRules.RemoveAll(rule => rule.Id == "rule-2");
        await vm.LoadAsync();

        vm.SelectedRule!.Rule.Id.Should().Be("rule-1");
        vm.Name.Should().Be("Rule 1");
        vm.Rules.Should().ContainSingle();
    }

    [Fact]
    public async Task NewRule_appends_a_rule_with_defaults_without_saving()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();

        vm.NewRuleCommand.Execute(null);

        vm.Rules.Should().HaveCount(2);
        vm.SelectedRule.Should().BeSameAs(vm.Rules[1]);
        vm.SelectedRule!.Rule.Id.Should().StartWith("rule-");
        vm.SelectedRule.Rule.Id.Should().NotBe("rule-1");
        vm.HasSelectedRule.Should().BeTrue();
        vm.Name.Should().Be("New rule");
        vm.Description.Should().BeEmpty();
        vm.DirectoryName.Should().BeEmpty();
        vm.RelativePathPattern.Should().BeEmpty();
        vm.RequiredProjectMarkersText.Should().BeEmpty();
        vm.ExcludedNamesText.Should().BeEmpty();
        vm.ExcludedPathsText.Should().BeEmpty();
        vm.Warning.Should().BeEmpty();
        vm.Scope.Should().Be(TemplateScope.DirectProjectChild);
        vm.StatusMessage.Should().Be("New custom rule created; fill in the match fields and save.");
        harness.Rules.SaveCustomRuleCalls.Should().Be(0);
    }

    [Fact]
    public async Task SaveRule_validates_selection_and_rule_shape()
    {
        var empty = new CustomRuleEditorViewModel(
            new RuleAuthoringHandler(InMemoryRuleStore.WithDotnetAndRules()),
            new FakeDialogService());
        await empty.SaveRuleCommand.ExecuteAsync(null);
        empty.StatusMessage.Should().Be("Select or create a custom rule to save.");

        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.Name = "   ";
        vm.DirectoryName = "  ";
        vm.RelativePathPattern = " ";
        await vm.SaveRuleCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be(
            "Name is required. A rule must define exactly one of: an exact directory name or a relative-path pattern.");
        harness.Rules.SaveCustomRuleCalls.Should().Be(0);

        vm.Name = "Rule 1";
        vm.DirectoryName = "cache";
        vm.RelativePathPattern = "**/tmp";
        await vm.SaveRuleCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be(
            "A rule must define exactly one of: an exact directory name or a relative-path pattern.");

        vm.RelativePathPattern = string.Empty;
        vm.DirectoryName = @"cache\sub";
        await vm.SaveRuleCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be(
            @"Directory name 'cache\sub' must be a single directory name without path separators.");
        harness.Rules.SaveCustomRuleCalls.Should().Be(0);
    }

    [Fact]
    public async Task SaveRule_trims_splits_updates_selection_and_saves()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.Name = "  Cache rule  ";
        vm.Description = "  Removes cache.  ";
        vm.DirectoryName = "  cache  ";
        vm.RelativePathPattern = "   ";
        vm.RequiredProjectMarkersText = " *.json , package.json;";
        vm.Scope = TemplateScope.DescendantsWithinProject;
        vm.ExcludedNamesText = " keep , saved ;";
        vm.ExcludedPathsText = @"C:\test\root\app, src/*";
        vm.Warning = "  Warning text.  ";

        await vm.SaveRuleCommand.ExecuteAsync(null);

        harness.Rules.SaveCustomRuleCalls.Should().Be(1);
        var saved = harness.Rules.SavedRules.Should().ContainSingle().Subject;
        saved.Id.Should().Be("rule-1");
        saved.Name.Should().Be("Cache rule");
        saved.Description.Should().Be("Removes cache.");
        saved.DirectoryName.Should().Be("cache");
        saved.RelativePathPattern.Should().BeNull();
        saved.RequiredProjectMarkers.Should().Equal("*.json", "package.json");
        saved.Scope.Should().Be(TemplateScope.DescendantsWithinProject);
        saved.ExcludedNames.Should().Equal("keep", "saved");
        saved.ExcludedPaths.Should().Equal(@"C:\test\root\app", "src/*");
        saved.Warning.Should().Be("Warning text.");
        vm.Rules.Should().ContainSingle();
        vm.SelectedRule.Should().BeSameAs(vm.Rules[0]);
        vm.SelectedRule!.Rule.Should().BeSameAs(saved);
        vm.Name.Should().Be("Cache rule");
        vm.RequiredProjectMarkersText.Should().Be("*.json, package.json");
        vm.StatusMessage.Should().Be("Saved custom rule 'Cache rule'.");

        vm.NewRuleCommand.Execute(null);
        vm.Name = "Pattern rule";
        vm.DirectoryName = "  ";
        vm.RelativePathPattern = "  **/tmp  ";
        await vm.SaveRuleCommand.ExecuteAsync(null);

        harness.Rules.SaveCustomRuleCalls.Should().Be(2);
        var patternRule = harness.Rules.SavedRules[1];
        patternRule.Id.Should().StartWith("rule-");
        patternRule.Name.Should().Be("Pattern rule");
        patternRule.DirectoryName.Should().BeNull();
        patternRule.RelativePathPattern.Should().Be("**/tmp");
        patternRule.Description.Should().BeEmpty();
        patternRule.Warning.Should().BeEmpty();
        patternRule.RequiredProjectMarkers.Should().BeEmpty();
        vm.Rules.Should().HaveCount(2);
        vm.SelectedRule!.Rule.Should().BeSameAs(patternRule);
        vm.StatusMessage.Should().Be("Saved custom rule 'Pattern rule'.");
    }

    [Fact]
    public async Task DeleteRule_confirms_deletes_and_selects_the_remaining_rule()
    {
        var harness = new Harness();
        harness.Rules.CustomRules.Add(Rule("rule-2", "Rule 2", "temp"));
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        harness.Dialogs.ConfirmResult = false;

        await vm.DeleteRuleCommand.ExecuteAsync(null);

        harness.Dialogs.Confirmations.Should().ContainSingle();
        harness.Dialogs.Confirmations[0].Title.Should().Be("Delete custom rule");
        harness.Dialogs.Confirmations[0].Message.Should().Be("Delete custom rule 'Rule 1'? Profiles referencing it lose the rule.");
        vm.Rules.Should().HaveCount(2);
        harness.Rules.DeletedRules.Should().BeEmpty();

        harness.Dialogs.ConfirmResult = true;
        await vm.DeleteRuleCommand.ExecuteAsync(null);

        harness.Rules.DeletedRules.Should().Equal("rule-1");
        vm.Rules.Should().ContainSingle();
        vm.SelectedRule!.Rule.Id.Should().Be("rule-2");
        vm.Name.Should().Be("Rule 2");
        vm.DirectoryName.Should().Be("temp");
        vm.StatusMessage.Should().Be("Deleted custom rule 'Rule 1'.");
        harness.Rules.CustomRules.Select(rule => rule.Id).Should().Equal("rule-2");

        await vm.DeleteRuleCommand.ExecuteAsync(null);

        vm.Rules.Should().BeEmpty();
        vm.SelectedRule.Should().BeNull();
        vm.HasSelectedRule.Should().BeFalse();
        vm.Name.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Deleted custom rule 'Rule 2'.");
        harness.Rules.DeletedRules.Should().Equal("rule-1", "rule-2");
        harness.Rules.CustomRules.Should().BeEmpty();

        await vm.DeleteRuleCommand.ExecuteAsync(null);
        harness.Dialogs.Confirmations.Should().HaveCount(3);
        vm.StatusMessage.Should().Be("Deleted custom rule 'Rule 2'.");
    }

    [Fact]
    public async Task Typing_in_the_editor_while_the_save_runs_keeps_the_newer_text()
    {
        GatedRuleStore? gate = null;
        var harness = new Harness(wrapRules: store => gate = new GatedRuleStore(store));
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        gate!.ArmSaves = true;

        var save = vm.SaveRuleCommand.ExecuteAsync(null);
        gate.SaveEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        // The user keeps typing while the write runs. The row takes the record that reached the store, but the
        // fields hold a newer draft than the one that was saved, so the completion may not reload over them.
        vm.Name = "Rule 1 renamed while saving";
        gate.SaveRelease.Set();
        await save;

        vm.Rules.Should().ContainSingle().Which.Rule.Name
            .Should().Be("Rule 1", "the row shows the record that reached the store");
        vm.Name.Should().Be("Rule 1 renamed while saving", "a draft typed over a pending save is newer than what was saved");
        vm.StatusMessage.Should().Be("Saved custom rule 'Rule 1'.");
    }

    [Fact]
    public async Task A_delete_requested_while_a_save_is_held_leaves_the_file_and_the_row_gone()
    {
        GatedRuleStore? gate = null;
        var harness = new Harness(wrapRules: store => gate = new GatedRuleStore(store));
        harness.Rules.CustomRules.Add(Rule("rule-2", "Rule 2", "temp"));
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        harness.Dialogs.ConfirmResult = true;
        gate!.ArmSaves = true;

        var save = vm.SaveRuleCommand.ExecuteAsync(null);
        gate.SaveEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        // The delete is requested while the save is still held at the store. The chain runs the two in request
        // order, so they cannot commit in reverse — the outcome is the same whichever order the writes land.
        vm.Name = "Rule 1 renamed";
        var delete = vm.DeleteRuleCommand.ExecuteAsync(null);
        delete.IsCompleted.Should().BeFalse("the delete is serialized behind the save still held at the store");

        gate.SaveRelease.Set();
        await Task.WhenAll(save, delete);

        vm.Rules.Select(item => item.Rule.Id).Should().Equal(new[] { "rule-2" },
            "after both commands finish the deleted rule's row is gone, not re-added by the save that completed last");
        harness.Rules.CustomRules.Select(rule => rule.Id).Should().Equal(new[] { "rule-2" },
            "and the rule's file is absent from the store as well");
        harness.Rules.DeletedRules.Should().Equal("rule-1");
        vm.SelectedRule!.Rule.Id.Should().Be("rule-2");
        vm.Name.Should().Be("Rule 2");
    }

    [Fact]
    public async Task Saving_a_rule_whose_confirmed_delete_is_in_flight_is_refused()
    {
        GatedRuleStore? gate = null;
        var harness = new Harness(wrapRules: store => gate = new GatedRuleStore(store));
        harness.Rules.CustomRules.Add(Rule("rule-2", "Rule 2", "temp"));
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        harness.Dialogs.ConfirmResult = true;
        gate!.ArmDeletes = true;

        var delete = vm.DeleteRuleCommand.ExecuteAsync(null);
        gate.DeleteEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the delete must be held inside its store write");

        // The user has already confirmed this rule's removal, so the chain ordering that fixed the reverse case
        // works against them here: the save is queued behind the delete and its write puts the deleted rule back.
        vm.Name = "Rule 1 renamed after the delete";
        var save = vm.SaveRuleCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Custom rule 'Rule 1' is being deleted; its save was not applied.");
        harness.Rules.SaveCustomRuleCalls.Should().Be(0, "the refused save never reaches the store");

        gate.DeleteRelease.Set();
        await Task.WhenAll(delete, save);

        harness.Rules.DeletedRules.Should().Equal("rule-1");
        harness.Rules.CustomRules.Select(rule => rule.Id).Should().Equal("rule-2");
        vm.Rules.Select(item => item.Rule.Id).Should().Equal("rule-2");
        vm.Name.Should().Be("Rule 2");
    }

    private static CustomRule Rule(string id, string name, string directoryName)
    {
        return new CustomRule
        {
            Id = id,
            Name = name,
            DirectoryName = directoryName,
        };
    }

    private static async Task<CustomRuleEditorViewModel> CreateLoadedAsync()
    {
        var vm = new CustomRuleEditorViewModel(
            new RuleAuthoringHandler(InMemoryRuleStore.WithDotnetAndRules()),
            new FakeDialogService());
        await vm.LoadAsync();
        return vm;
    }

    private sealed class Harness
    {
        public InMemoryRuleStore Rules { get; } = InMemoryRuleStore.WithDotnetAndRules();

        public FakeDialogService Dialogs { get; } = new();

        public CustomRuleEditorViewModel ViewModel { get; }

        public Harness(Func<IRuleStore, IRuleStore>? wrapRules = null)
        {
            ViewModel = new CustomRuleEditorViewModel(
                new RuleAuthoringHandler(wrapRules?.Invoke(Rules) ?? Rules),
                Dialogs);
        }
    }
}
