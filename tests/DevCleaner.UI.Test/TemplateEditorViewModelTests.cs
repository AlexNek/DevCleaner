using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class TemplateEditorViewModelTests
{
    [Fact]
    public async Task Load_populates_templates_selects_the_first_and_shows_built_in_fields()
    {
        var vm = await CreateLoadedAsync();

        vm.Templates.Select(item => item.DisplayName).Should()
            .Equal(".NET / C# (built-in)", "JavaScript / TypeScript (built-in)", "My cache (user)");
        vm.SelectedTemplate!.Template.Id.Should().Be("dotnet");
        vm.IsEditable.Should().BeFalse();
        vm.ScopeOptions.Should().BeSameAs(ScopeOption.All);
        vm.DecisionOptions.Should().BeSameAs(DecisionOption.All);
        vm.Name.Should().Be(".NET / C#");
        vm.Description.Should().Be("Build outputs.");
        vm.CandidateDirectoryNamesText.Should().Be("bin, obj");
        vm.MarkerPatternsText.Should().Be("*.csproj, *.sln");
        vm.ExcludedNamesText.Should().BeEmpty();
        vm.Warning.Should().Be("Build outputs may be regenerated.");
        vm.Consequence.Should().Be("Requires rebuild.");
        vm.Scope.Should().Be(TemplateScope.DirectProjectChild);
        vm.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        vm.IsBuildArtifact.Should().BeTrue();
        vm.IsDependencyFolder.Should().BeFalse();
    }

    [Fact]
    public async Task Selecting_templates_updates_fields_and_editability()
    {
        var vm = await CreateLoadedAsync();

        vm.SelectedTemplate = vm.Templates[1];

        vm.IsEditable.Should().BeFalse();
        vm.Name.Should().Be("JavaScript / TypeScript");
        vm.CandidateDirectoryNamesText.Should().Be("node_modules");
        vm.MarkerPatternsText.Should().Be("package.json");
        vm.IsDependencyFolder.Should().BeTrue();

        vm.SelectedTemplate = vm.Templates[2];

        vm.IsEditable.Should().BeTrue();
        vm.Name.Should().Be("My cache");
        vm.Description.Should().Be("User cache folders.");
        vm.CandidateDirectoryNamesText.Should().Be("cache");
        vm.MarkerPatternsText.Should().Be("custom.marker");
        vm.Warning.Should().BeEmpty();
        vm.Consequence.Should().BeEmpty();
        vm.IsDependencyFolder.Should().BeFalse();
        vm.IsBuildArtifact.Should().BeTrue();

        vm.SelectedTemplate = null;

        vm.IsEditable.Should().BeFalse();
        vm.Name.Should().BeEmpty();
        vm.Description.Should().BeEmpty();
        vm.CandidateDirectoryNamesText.Should().BeEmpty();
        vm.MarkerPatternsText.Should().BeEmpty();
        vm.ExcludedNamesText.Should().BeEmpty();
        vm.Warning.Should().BeEmpty();
        vm.Consequence.Should().BeEmpty();
        vm.Scope.Should().Be(TemplateScope.DirectProjectChild);
        vm.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        vm.IsBuildArtifact.Should().BeTrue();
        vm.IsDependencyFolder.Should().BeFalse();
    }

    [Fact]
    public async Task Load_preserves_the_selected_template_and_falls_back_to_the_first()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.SelectedTemplate = vm.Templates[2];

        await vm.LoadAsync();
        vm.SelectedTemplate!.Template.Id.Should().Be("user-a");
        vm.Name.Should().Be("My cache");

        harness.Rules.UserTemplates.Clear();
        await vm.LoadAsync();

        vm.SelectedTemplate!.Template.Id.Should().Be("dotnet");
        vm.Name.Should().Be(".NET / C#");
        vm.Templates.Should().HaveCount(2);
    }

    [Fact]
    public async Task NewTemplate_appends_an_editable_template_with_defaults_without_saving()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();

        vm.NewTemplateCommand.Execute(null);

        vm.Templates.Should().HaveCount(4);
        vm.SelectedTemplate.Should().BeSameAs(vm.Templates[3]);
        vm.SelectedTemplate!.Template.Id.Should().StartWith("user-");
        vm.SelectedTemplate.Template.Id.Should().NotBe("user-a");
        vm.IsEditable.Should().BeTrue();
        vm.Name.Should().Be("New template");
        vm.Description.Should().BeEmpty();
        vm.CandidateDirectoryNamesText.Should().BeEmpty();
        vm.MarkerPatternsText.Should().BeEmpty();
        vm.ExcludedNamesText.Should().BeEmpty();
        vm.Warning.Should().BeEmpty();
        vm.Consequence.Should().BeEmpty();
        vm.Scope.Should().Be(TemplateScope.DirectProjectChild);
        vm.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        vm.IsBuildArtifact.Should().BeTrue();
        vm.IsDependencyFolder.Should().BeFalse();
        vm.StatusMessage.Should().Be("New user template created; edit it and save to keep it.");
        harness.Rules.SaveUserTemplateCalls.Should().Be(0);
    }

    [Fact]
    public async Task DuplicateTemplate_requires_a_selection_and_creates_an_editable_copy()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.SelectedTemplate = null;

        vm.DuplicateTemplateCommand.Execute(null);

        vm.StatusMessage.Should().Be("Select a template to duplicate.");
        vm.Templates.Should().HaveCount(3);

        vm.SelectedTemplate = vm.Templates[0];
        vm.DuplicateTemplateCommand.Execute(null);

        vm.Templates.Should().HaveCount(4);
        var copy = vm.SelectedTemplate!;
        copy.Should().BeSameAs(vm.Templates[3]);
        copy.Template.Id.Should().StartWith("user-");
        copy.Template.Id.Should().NotBe("dotnet");
        copy.Template.Name.Should().Be(".NET / C# (copy)");
        copy.Template.IsBuiltIn.Should().BeFalse();
        vm.IsEditable.Should().BeTrue();
        vm.Name.Should().Be(".NET / C# (copy)");
        vm.CandidateDirectoryNamesText.Should().Be("bin, obj");
        vm.MarkerPatternsText.Should().Be("*.csproj, *.sln");
        vm.Warning.Should().Be("Build outputs may be regenerated.");
        vm.Consequence.Should().Be("Requires rebuild.");
        vm.StatusMessage.Should().Be("Duplicated into an editable user template; save to keep it.");
        harness.Rules.SaveUserTemplateCalls.Should().Be(0);
    }

    [Fact]
    public async Task SaveTemplate_handles_missing_selection_built_ins_and_validation_errors()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.SelectedTemplate = null;
        await vm.SaveTemplateCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Select a template to save.");
        harness.Rules.SaveUserTemplateCalls.Should().Be(0);

        vm.SelectedTemplate = vm.Templates[0];
        await vm.SaveTemplateCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Built-in templates are read-only; duplicate it into a user template first.");
        harness.Rules.SaveUserTemplateCalls.Should().Be(0);

        vm.SelectedTemplate = vm.Templates[2];
        vm.Name = "   ";
        vm.CandidateDirectoryNamesText = "  , ; ";
        await vm.SaveTemplateCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Name is required. A template needs at least one candidate directory name.");
        harness.Rules.SaveUserTemplateCalls.Should().Be(0);
        vm.SelectedTemplate.Template.Id.Should().Be("user-a");
    }

    [Fact]
    public async Task SaveTemplate_trims_splits_updates_the_list_and_saves()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.SelectedTemplate = vm.Templates[2];
        vm.Name = "  My cache  ";
        vm.Description = "  Cache dirs.  ";
        vm.CandidateDirectoryNamesText = " cache ; temp,\n junk ;";
        vm.MarkerPatternsText = "*.marker, marker.txt;";
        vm.ExcludedNamesText = "keep,  , saved;";
        vm.Warning = "  Careful.  ";
        vm.Consequence = "  Regenerates.  ";
        vm.Scope = TemplateScope.DescendantsWithinProject;
        vm.SuggestedDecision = CleanupDecision.Archive;
        vm.IsBuildArtifact = false;
        vm.IsDependencyFolder = true;
        vm.IsGeneratedOutput = true;
        vm.RequiresOutputEvidence = true;

        await vm.SaveTemplateCommand.ExecuteAsync(null);

        harness.Rules.SaveUserTemplateCalls.Should().Be(1);
        var saved = harness.Rules.SavedTemplates.Should().ContainSingle().Subject;
        saved.Id.Should().Be("user-a");
        saved.Name.Should().Be("My cache");
        saved.Description.Should().Be("Cache dirs.");
        saved.CandidateDirectoryNames.Should().Equal("cache", "temp", "junk");
        saved.MarkerPatterns.Should().Equal("*.marker", "marker.txt");
        saved.ExcludedNames.Should().Equal("keep", "saved");
        saved.Warning.Should().Be("Careful.");
        saved.Consequence.Should().Be("Regenerates.");
        saved.Scope.Should().Be(TemplateScope.DescendantsWithinProject);
        saved.SuggestedDecision.Should().Be(CleanupDecision.Archive);
        saved.IsBuildArtifact.Should().BeFalse();
        saved.IsDependencyFolder.Should().BeTrue();
        saved.IsGeneratedOutput.Should().BeTrue();
        saved.RequiresOutputEvidence.Should().BeTrue();
        saved.IsBuiltIn.Should().BeFalse();
        vm.Templates.Should().HaveCount(3);
        vm.SelectedTemplate.Should().BeSameAs(vm.Templates[2]);
        vm.SelectedTemplate!.Template.Should().BeSameAs(saved);
        vm.Templates[2].DisplayName.Should().Be("My cache (user)");
        vm.Name.Should().Be("My cache");
        vm.CandidateDirectoryNamesText.Should().Be("cache, temp, junk");
        vm.StatusMessage.Should().Be("Saved template 'My cache'.");
    }

    [Fact]
    public async Task SaveTemplate_appends_a_new_user_template()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.NewTemplateCommand.Execute(null);
        vm.Name = "Assets";
        vm.CandidateDirectoryNamesText = "assets";

        await vm.SaveTemplateCommand.ExecuteAsync(null);

        harness.Rules.SaveUserTemplateCalls.Should().Be(1);
        var saved = harness.Rules.SavedTemplates.Should().ContainSingle().Subject;
        saved.Id.Should().StartWith("user-");
        saved.Name.Should().Be("Assets");
        saved.CandidateDirectoryNames.Should().Equal("assets");
        vm.Templates.Should().HaveCount(4);
        vm.SelectedTemplate!.Template.Should().BeSameAs(saved);
        vm.StatusMessage.Should().Be("Saved template 'Assets'.");
    }

    [Fact]
    public async Task DeleteTemplate_protects_built_ins_and_deletes_user_templates_after_confirmation()
    {
        var harness = new Harness();
        var vm = harness.ViewModel;
        await vm.LoadAsync();

        await vm.DeleteTemplateCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Built-in templates cannot be deleted.");
        harness.Dialogs.Confirmations.Should().BeEmpty();
        harness.Rules.DeletedTemplates.Should().BeEmpty();

        vm.SelectedTemplate = vm.Templates[2];
        harness.Dialogs.ConfirmResult = false;
        await vm.DeleteTemplateCommand.ExecuteAsync(null);

        harness.Dialogs.Confirmations.Should().ContainSingle();
        harness.Dialogs.Confirmations[0].Title.Should().Be("Delete template");
        harness.Dialogs.Confirmations[0].Message.Should().Be("Delete user template 'My cache'? Roots referencing it lose the rule.");
        vm.Templates.Should().HaveCount(3);
        harness.Rules.DeletedTemplates.Should().BeEmpty();

        vm.SelectedTemplate = null;
        await vm.DeleteTemplateCommand.ExecuteAsync(null);
        harness.Dialogs.Confirmations.Should().ContainSingle();

        harness.Dialogs.ConfirmResult = true;
        vm.SelectedTemplate = vm.Templates[2];
        await vm.DeleteTemplateCommand.ExecuteAsync(null);

        harness.Rules.DeletedTemplates.Should().Equal("user-a");
        vm.Templates.Should().HaveCount(2);
        vm.SelectedTemplate.Should().BeSameAs(vm.Templates[0]);
        vm.SelectedTemplate!.Template.Id.Should().Be("dotnet");
        vm.Name.Should().Be(".NET / C#");
        vm.StatusMessage.Should().Be("Deleted template 'My cache'.");
        harness.Rules.UserTemplates.Should().BeEmpty();
    }

    [Fact]
    public async Task Typing_in_the_editor_while_the_save_runs_keeps_the_newer_text()
    {
        GatedRuleStore? gate = null;
        var harness = new Harness(wrapRules: store => gate = new GatedRuleStore(store));
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.SelectedTemplate = vm.Templates[2];
        vm.Name = "My cache";
        gate!.ArmSaves = true;

        var save = vm.SaveTemplateCommand.ExecuteAsync(null);
        gate.SaveEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        // The user keeps typing while the write runs. The row takes the record that reached the store, but the
        // fields hold a newer draft than the one that was saved, so the completion may not reload over them.
        vm.Name = "My cache renamed while saving";
        gate.SaveRelease.Set();
        await save;

        vm.Templates.Should().ContainSingle(item => item.Template.Id == "user-a").Which.Template.Name
            .Should().Be("My cache", "the row shows the record that reached the store");
        vm.Name.Should().Be("My cache renamed while saving", "a draft typed over a pending save is newer than what was saved");
        vm.StatusMessage.Should().Be("Saved template 'My cache'.");
    }

    [Fact]
    public async Task A_delete_requested_while_a_save_is_held_leaves_the_file_and_the_row_gone()
    {
        GatedRuleStore? gate = null;
        var harness = new Harness(wrapRules: store => gate = new GatedRuleStore(store));
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.SelectedTemplate = vm.Templates[2];
        harness.Dialogs.ConfirmResult = true;
        gate!.ArmSaves = true;

        var save = vm.SaveTemplateCommand.ExecuteAsync(null);
        gate.SaveEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        // The delete is requested while the save is still held at the store. The chain runs the two in request
        // order, so they cannot commit in reverse — the outcome is the same whichever order the writes land.
        vm.Name = "My cache renamed";
        var delete = vm.DeleteTemplateCommand.ExecuteAsync(null);
        delete.IsCompleted.Should().BeFalse("the delete is serialized behind the save still held at the store");

        gate.SaveRelease.Set();
        await Task.WhenAll(save, delete);

        vm.Templates.Select(item => item.Template.Id).Should().Equal(new[] { "dotnet", "javascript-typescript" },
            "after both commands finish the deleted template's row is gone, not re-added by the save that completed last");
        harness.Rules.UserTemplates.Should().BeEmpty();
        harness.Rules.DeletedTemplates.Should().Equal("user-a");
        vm.SelectedTemplate!.Template.Id.Should().Be("dotnet");
        vm.Name.Should().Be(".NET / C#");
    }

    [Fact]
    public async Task Saving_a_template_whose_confirmed_delete_is_in_flight_is_refused()
    {
        GatedRuleStore? gate = null;
        var harness = new Harness(wrapRules: store => gate = new GatedRuleStore(store));
        var vm = harness.ViewModel;
        await vm.LoadAsync();
        vm.SelectedTemplate = vm.Templates[2];
        harness.Dialogs.ConfirmResult = true;
        gate!.ArmDeletes = true;

        var delete = vm.DeleteTemplateCommand.ExecuteAsync(null);
        gate.DeleteEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue("the delete must be held inside its store write");

        // The reverse of the case the chain fixed, seen from the other side: a save queued behind a delete the user
        // has already confirmed writes the deleted template back, so it is refused at the click instead.
        vm.Name = "My cache renamed after the delete";
        var save = vm.SaveTemplateCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Template 'My cache' is being deleted; its save was not applied.");
        harness.Rules.SaveUserTemplateCalls.Should().Be(0, "the refused save never reaches the store");

        gate.DeleteRelease.Set();
        await Task.WhenAll(delete, save);

        harness.Rules.DeletedTemplates.Should().Equal("user-a");
        harness.Rules.UserTemplates.Should().BeEmpty();
        vm.Templates.Select(item => item.Template.Id).Should().Equal("dotnet", "javascript-typescript");
        vm.Name.Should().Be(".NET / C#");
    }

    private static async Task<TemplateEditorViewModel> CreateLoadedAsync()
    {
        var vm = new TemplateEditorViewModel(
            new RuleAuthoringHandler(InMemoryRuleStore.WithDotnetAndRules()),
            new FakeDialogService());
        await vm.LoadAsync();
        return vm;
    }

    private sealed class Harness
    {
        public InMemoryRuleStore Rules { get; } = InMemoryRuleStore.WithDotnetAndRules();

        public FakeDialogService Dialogs { get; } = new();

        public TemplateEditorViewModel ViewModel { get; }

        public Harness(Func<IRuleStore, IRuleStore>? wrapRules = null)
        {
            ViewModel = new TemplateEditorViewModel(
                new RuleAuthoringHandler(wrapRules?.Invoke(Rules) ?? Rules),
                Dialogs);
        }
    }
}
