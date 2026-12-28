using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class ProfileFieldsViewModelTests
{
    [Fact]
    public void LoadRules_populates_rule_toggles_and_preserves_current_state_when_ids_are_null()
    {
        var store = InMemoryRuleStore.WithDotnetAndRules();
        var templates = Templates(store);
        var rules = store.CustomRules.ToList();
        var vm = new ProfileFieldsViewModel();

        vm.LoadRules(templates, rules, ["rule-1"]);

        vm.CustomRuleToggles.Should().ContainSingle();
        vm.CustomRuleToggles[0].RuleId.Should().Be("rule-1");
        vm.CustomRuleToggles[0].Name.Should().Be("Rule 1");
        vm.CustomRuleToggles[0].IsEnabled.Should().BeTrue();

        vm.CustomRuleToggles[0].IsEnabled = false;
        vm.LoadRules(templates, rules, null);
        vm.CustomRuleToggles[0].IsEnabled.Should().BeFalse();

        vm.LoadRules(templates, rules, ["RULE-1"]);
        vm.CustomRuleToggles[0].IsEnabled.Should().BeTrue();

        vm.LoadRules(templates, rules, []);
        vm.CustomRuleToggles[0].IsEnabled.Should().BeFalse();
    }

    [Fact]
    public void LoadProfile_copies_values_roots_toggles_and_formats_age()
    {
        var vm = CreateLoaded();
        var profile = new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots = [new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = ["dotnet"] }],
            CustomRuleIds = ["rule-1"],
            Exclusions = [@"C:\test\root\keep", "*/skip"],
            ArchiveDirectory = @"D:\test\archive",
            AgeThresholdDays = 45,
            AllowPermanentDeletion = true,
            ProtectionLevel = ProtectionLevel.Balanced,
        };

        vm.LoadProfile(profile);

        vm.ProfileName.Should().Be("Work");
        vm.Roots.Should().ContainSingle();
        vm.Roots[0].Path.Should().Be(@"C:\test\root");
        vm.Roots[0].Templates.Select(template => template.TemplateId).Should().Equal("user-a");
        vm.Roots[0].Templates[0].Name.Should().Be("My cache");
        vm.Roots[0].Templates[0].IsEnabled.Should().BeFalse();
        vm.Roots[0].EnabledTemplateIds.Should().BeEmpty();
        vm.CustomRuleToggles.Should().ContainSingle(toggle => toggle.RuleId == "rule-1" && toggle.IsEnabled);
        vm.ExclusionsText.Should().Be(@"C:\test\root\keep" + Environment.NewLine + "*/skip");
        vm.ArchiveDirectory.Should().Be(@"D:\test\archive");
        vm.AgeThresholdDaysText.Should().Be("45");
        vm.AllowPermanentDeletion.Should().BeTrue();
        vm.ProtectionLevel.Should().Be(ProtectionLevel.Balanced);

        vm.LoadProfile(profile with
        {
            Roots = [],
            CustomRuleIds = [],
            Exclusions = [],
            ArchiveDirectory = null,
            AgeThresholdDays = null,
            AllowPermanentDeletion = false,
            ProtectionLevel = ProtectionLevel.Paranoid,
        });

        vm.Roots.Should().BeEmpty();
        vm.CustomRuleToggles.Should().ContainSingle(toggle => toggle.RuleId == "rule-1" && !toggle.IsEnabled);
        vm.ExclusionsText.Should().BeEmpty();
        vm.ArchiveDirectory.Should().BeEmpty();
        vm.AgeThresholdDaysText.Should().BeEmpty();
        vm.AllowPermanentDeletion.Should().BeFalse();
        vm.ProtectionLevel.Should().Be(ProtectionLevel.Paranoid);
    }

    [Fact]
    public void LoadRules_rebuilds_root_toggles_preserving_selection()
    {
        var store = InMemoryRuleStore.WithDotnetAndRules();
        store.UserTemplates.Add(UserTemplate("user-b", "Extra cache"));
        var templates = Templates(store);
        var rules = store.CustomRules.ToList();
        var vm = new ProfileFieldsViewModel();
        vm.LoadRules(templates, rules, null);
        vm.LoadProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots = [new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = ["user-b"] }],
        });
        vm.Roots[0].Templates.Select(template => template.TemplateId).Should().Equal("user-b", "user-a");
        vm.Roots[0].Templates[0].IsEnabled = false;
        vm.Roots[0].Templates[1].IsEnabled = true;

        store.UserTemplates.Add(UserTemplate("user-c", "Zeta cache"));
        vm.LoadRules(Templates(store), rules, null);

        vm.Roots[0].Templates.Select(template => template.TemplateId).Should()
            .Equal("user-b", "user-a", "user-c");
        vm.Roots[0].Templates[0].IsEnabled.Should().BeFalse();
        vm.Roots[0].Templates[1].IsEnabled.Should().BeTrue();
        vm.Roots[0].Templates[2].IsEnabled.Should().BeFalse();
        vm.Roots[0].EnabledTemplateIds.Should().Equal("user-a");
    }

    [Fact]
    public void AddRootPath_validates_input_and_lists_user_templates_without_enabling_them()
    {
        var vm = CreateLoaded();
        vm.LoadProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots = [new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = [] }],
        });

        vm.AddRootPath("relative\\path").Should().BeFalse();
        vm.StatusMessage.Should().Be(@"'relative\path' is not an absolute folder path.");
        vm.AddRootPath("   ").Should().BeFalse();
        vm.StatusMessage.Should().Be("'   ' is not an absolute folder path.");
        vm.AddRootPath(null).Should().BeFalse();
        vm.StatusMessage.Should().Be("'' is not an absolute folder path.");

        vm.AddRootPath(@"c:\TEST\root").Should().BeFalse();
        vm.StatusMessage.Should().Be(@"Root 'c:\TEST\root' is already configured for this profile.");
        vm.Roots.Should().HaveCount(1);

        vm.AddRootPath("c:/work/repo").Should().BeTrue();
        vm.Roots.Should().HaveCount(2);
        vm.Roots[1].Path.Should().Be(@"c:\work\repo");
        vm.Roots[1].Templates.Select(template => template.TemplateId).Should().Equal("user-a");
        vm.Roots[1].Templates[0].Name.Should().Be("My cache");
        vm.Roots[1].Templates[0].IsEnabled.Should().BeFalse();
        vm.Roots[1].EnabledTemplateIds.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            @"Added root 'c:\work\repo'. Built-in templates are detected automatically; user templates can be enabled if needed.");
    }

    [Fact]
    public void AddRootPath_leaves_user_templates_unchecked_and_handles_no_templates()
    {
        var store = InMemoryRuleStore.WithDotnetAndRules();
        var userOnly = new ProfileFieldsViewModel();
        userOnly.LoadRules([store.UserTemplates[0]], [], null);

        userOnly.AddRootPath(@"C:\test\root").Should().BeTrue();
        userOnly.Roots[0].Templates.Select(template => template.TemplateId).Should().Equal("user-a");
        userOnly.Roots[0].EnabledTemplateIds.Should().BeEmpty();

        var empty = new ProfileFieldsViewModel();
        empty.LoadRules([], [], null);

        empty.AddRootPath(@"C:\test\root").Should().BeTrue();
        empty.Roots[0].Templates.Should().BeEmpty();
        empty.Roots[0].EnabledTemplateIds.Should().BeEmpty();
    }

    [Fact]
    public void LoadProfile_collapses_nested_roots_keeping_broader_roots_in_order()
    {
        var vm = CreateLoaded();

        vm.LoadProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots =
            [
                new RootConfiguration { Path = @"C:\test\root\src\deep", EnabledTemplateIds = ["dotnet"] },
                new RootConfiguration { Path = @"C:\test\other", EnabledTemplateIds = ["dotnet"] },
                new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = ["dotnet"] },
                new RootConfiguration { Path = @"C:\test\other\child", EnabledTemplateIds = ["dotnet"] },
            ],
        });

        vm.Roots.Select(root => root.Path).Should().Equal(@"C:\test\other", @"C:\test\root");
        vm.StatusMessage.Should().Be(
            @"Skipped nested roots 'C:\test\root\src\deep', 'C:\test\other\child': they are already inside another configured root.");
    }

    [Fact]
    public void AddRootPath_rejects_a_root_inside_a_configured_root()
    {
        var vm = CreateLoaded();
        vm.LoadProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots = [new RootConfiguration { Path = @"C:\test\root" }],
        });

        vm.AddRootPath(@"C:\test\root\src").Should().BeFalse();

        vm.Roots.Select(root => root.Path).Should().Equal(@"C:\test\root");
        vm.StatusMessage.Should().Be(
            @"Root 'C:\test\root\src' is inside configured root 'C:\test\root' and was not added.");
    }

    [Fact]
    public void AddRootPath_removes_nested_roots_when_a_broader_root_is_added()
    {
        var vm = CreateLoaded();
        vm.LoadProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots =
            [
                new RootConfiguration { Path = @"C:\test\root\src" },
                new RootConfiguration { Path = @"C:\test\root\docs" },
            ],
        });

        vm.AddRootPath(@"C:\test\root").Should().BeTrue();

        vm.Roots.Select(root => root.Path).Should().Equal(@"C:\test\root");
        vm.StatusMessage.Should().Be(
            @"Added root 'C:\test\root' and removed nested root(s) 'C:\test\root\src', 'C:\test\root\docs'. Built-in templates are detected automatically; user templates can be enabled if needed.");
    }

    [Fact]
    public void SummaryText_reflects_roots_rules_and_exclusions_and_notifies_on_changes()
    {
        var vm = CreateLoaded();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SummaryText.Should().Be("0 roots · 1 custom rule · 0 exclusions");

        vm.AddRootPath(@"C:\test\root").Should().BeTrue();
        vm.SummaryText.Should().Be("1 root · 1 custom rule · 0 exclusions");

        vm.ExclusionsText = "C:\\test\\root\\keep" + Environment.NewLine + "*/skip";
        vm.SummaryText.Should().Be("1 root · 1 custom rule · 2 exclusions");
        changed.Should().Contain(nameof(ProfileFieldsViewModel.SummaryText));

        vm.LoadProfile(new Profile { Id = "p1", Name = "Work" });
        vm.SummaryText.Should().Be("0 roots · 1 custom rule · 0 exclusions");
    }

    [Fact]
    public void ParseAgeThresholdDays_parses_whole_days_and_treats_invalid_as_null()
    {
        var vm = new ProfileFieldsViewModel();

        vm.ParseAgeThresholdDays().Should().BeNull();
        vm.AgeThresholdDaysText = " 45 ";
        vm.ParseAgeThresholdDays().Should().Be(45);
        vm.AgeThresholdDaysText = "0";
        vm.ParseAgeThresholdDays().Should().Be(0);
        vm.AgeThresholdDaysText = "-1";
        vm.ParseAgeThresholdDays().Should().BeNull();
        vm.AgeThresholdDaysText = "abc";
        vm.ParseAgeThresholdDays().Should().BeNull();
        vm.AgeThresholdDaysText = "7.5";
        vm.ParseAgeThresholdDays().Should().BeNull();
    }

    [Fact]
    public void BuildProfile_maps_fields_with_defaults_and_trimmed_values()
    {
        var vm = CreateLoaded();

        var defaults = vm.BuildProfile("p1");

        defaults.Id.Should().Be("p1");
        defaults.Name.Should().Be("Profile");
        defaults.Roots.Should().BeEmpty();
        defaults.CustomRuleIds.Should().BeEmpty();
        defaults.Exclusions.Should().BeEmpty();
        defaults.ArchiveDirectory.Should().BeNull();
        defaults.AgeThresholdDays.Should().BeNull();
        defaults.AllowPermanentDeletion.Should().BeFalse();
        defaults.ProtectionLevel.Should().Be(ProtectionLevel.Balanced);

        vm.ProfileName = "  Work  ";
        vm.AgeThresholdDaysText = " 30 ";
        vm.ExclusionsText = "  \r\n C:\\test\\root\\keep \n\n */skip \r\n";
        vm.ArchiveDirectory = "  c:/test/archive  ";
        vm.AllowPermanentDeletion = true;
        vm.ProtectionLevel = ProtectionLevel.Paranoid;
        vm.AddRootPath(@"C:\test\root").Should().BeTrue();
        vm.Roots[0].Templates.Single().IsEnabled = true;
        vm.CustomRuleToggles[0].IsEnabled = true;

        var built = vm.BuildProfile("p2");

        built.Id.Should().Be("p2");
        built.Name.Should().Be("Work");
        built.Roots.Should().ContainSingle();
        built.Roots[0].Path.Should().Be(@"C:\test\root");
        built.Roots[0].EnabledTemplateIds.Should().Equal("user-a");
        built.CustomRuleIds.Should().Equal("rule-1");
        built.Exclusions.Should().Equal(@"C:\test\root\keep", "*/skip");
        built.ArchiveDirectory.Should().Be(@"c:\test\archive");
        built.AgeThresholdDays.Should().Be(30);
        built.AllowPermanentDeletion.Should().BeTrue();
        built.ProtectionLevel.Should().Be(ProtectionLevel.Paranoid);

        vm.ArchiveDirectory = "   ";
        vm.BuildProfile("p3").ArchiveDirectory.Should().BeNull();
    }

    [Fact]
    public void AgeThresholdChanged_fires_only_for_user_edits()
    {
        var vm = CreateLoaded();
        var changes = 0;
        vm.AgeThresholdChanged += () => changes++;

        vm.AgeThresholdDaysText = "30";
        changes.Should().Be(1);

        vm.LoadProfile(new Profile { Id = "p1", Name = "Work", AgeThresholdDays = 45 });
        changes.Should().Be(1);
        vm.AgeThresholdDaysText.Should().Be("45");

        vm.AgeThresholdDaysText = "46";
        changes.Should().Be(2);

        vm.UpdateExclusions(new Profile { Id = "p1", Name = "Work", Exclusions = [@"C:\test\root\keep"] });
        vm.ExclusionsText.Should().Be(@"C:\test\root\keep");

        vm.LoadProfile(new Profile { Id = "p1", Name = "Work", AgeThresholdDays = null });
        vm.AgeThresholdDaysText.Should().BeEmpty();
        changes.Should().Be(2);
    }

    private static ProfileFieldsViewModel CreateLoaded()
    {
        var store = InMemoryRuleStore.WithDotnetAndRules();
        var vm = new ProfileFieldsViewModel();
        vm.LoadRules(Templates(store), store.CustomRules.ToList(), null);
        return vm;
    }

    private static IReadOnlyList<CleanupTemplate> Templates(InMemoryRuleStore store)
    {
        return store.BuiltInTemplates.Concat(store.UserTemplates).ToList();
    }

    private static CleanupTemplate UserTemplate(string id, string name)
    {
        return new CleanupTemplate
        {
            Id = id,
            Name = name,
            CandidateDirectoryNames = ["cache"],
            MarkerPatterns = ["custom.marker"],
        };
    }
}
