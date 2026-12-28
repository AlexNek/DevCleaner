using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class RootItemViewModelTests
{
    [Fact]
    public void Constructor_builds_toggles_for_user_templates_with_case_insensitive_enabled_ids()
    {
        var root = new RootItemViewModel(
            @"C:\test\root",
            [Template("dotnet", ".NET / C#", true), Template("user-a", "My cache", false)],
            ["USER-A"]);

        root.Path.Should().Be(@"C:\test\root");
        root.Templates.Should().ContainSingle();
        root.Templates[0].TemplateId.Should().Be("user-a");
        root.Templates[0].Name.Should().Be("My cache");
        root.Templates[0].IsEnabled.Should().BeTrue();
        root.EnabledTemplateIds.Should().Equal("user-a");
    }

    [Fact]
    public void Auto_detected_built_in_templates_are_not_listed_or_kept_enabled()
    {
        var root = new RootItemViewModel(
            @"C:\test\root",
            [Template("dotnet", ".NET / C#", true), Template("user-a", "My cache", false)],
            ["dotnet"]);

        root.Templates.Select(template => template.TemplateId).Should().Equal("user-a");
        root.Templates[0].IsEnabled.Should().BeFalse();
        root.EnabledTemplateIds.Should().BeEmpty();
    }

    [Fact]
    public void EnabledTemplateIds_follow_toggle_state()
    {
        var root = new RootItemViewModel(
            @"C:\test\root",
            [
                Template("user-a", "Alpha cache", false),
                Template("user-b", "Beta cache", false),
            ],
            ["user-b"]);

        root.Templates[0].IsEnabled = true;
        root.Templates[1].IsEnabled = false;

        root.EnabledTemplateIds.Should().Equal("user-a");
    }

    [Fact]
    public void RebuildTemplates_preserves_currently_enabled_ids()
    {
        var root = new RootItemViewModel(
            @"C:\test\root",
            [
                Template("dotnet", ".NET / C#", true),
                Template("user-a", "My cache", false),
                Template("user-b", "Extra cache", false),
            ],
            ["user-b"]);
        root.Templates[0].IsEnabled = false;
        root.Templates[1].IsEnabled = true;

        root.RebuildTemplates(
        [
            Template("dotnet", ".NET / C#", true),
            Template("javascript-typescript", "JavaScript / TypeScript", true),
            Template("user-a", "My cache renamed", false),
            Template("user-b", "Extra cache", false),
            Template("user-c", "Zeta cache", false),
        ]);

        root.Templates.Select(template => template.TemplateId).Should()
            .Equal("user-b", "user-a", "user-c");
        root.Templates[0].IsEnabled.Should().BeFalse();
        root.Templates[1].IsEnabled.Should().BeTrue();
        root.Templates[2].IsEnabled.Should().BeFalse();
        root.Templates[1].Name.Should().Be("My cache renamed");
        root.EnabledTemplateIds.Should().Equal("user-a");
    }

    [Fact]
    public void Templates_are_sorted_alphabetically_by_name()
    {
        var root = new RootItemViewModel(
            @"C:\test\root",
            [
                Template("user-z", "Zeta cache", false),
                Template("dotnet", ".NET / C#", true),
                Template("user-a", "Alpha cache", false),
            ],
            []);

        root.Templates.Select(template => template.Name).Should().Equal(
            "Alpha cache",
            "Zeta cache");
    }

    [Fact]
    public void RuleToggle_exposes_rule_id_name_and_enabled_state()
    {
        var toggle = new RuleToggleViewModel("rule-1", "Rule 1", true);

        toggle.RuleId.Should().Be("rule-1");
        toggle.Name.Should().Be("Rule 1");
        toggle.IsEnabled.Should().BeTrue();

        toggle.IsEnabled = false;

        toggle.IsEnabled.Should().BeFalse();
    }

    private static CleanupTemplate Template(string id, string name, bool isBuiltIn)
    {
        return new CleanupTemplate
        {
            Id = id,
            Name = name,
            IsBuiltIn = isBuiltIn,
        };
    }
}
