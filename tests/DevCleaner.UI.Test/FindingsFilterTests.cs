using System.Collections.Specialized;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class FindingsFilterTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    [Fact]
    public void Constructor_sets_defaults_and_status_options()
    {
        var filter = new FindingsFilter();

        filter.RootFilter.Should().Be(FindingsFilter.AllRoots);
        filter.TemplateFilter.Should().Be(FindingsFilter.AllTemplates);
        filter.DecisionFilter.Should().Be(FindingsFilter.AllDecisions);
        filter.StatusFilter.Should().Be(FindingsFilter.AllStatuses);
        filter.AgeFilter.Should().Be(FindingsFilter.AllAges);
        filter.MinSizeMbText.Should().BeEmpty();
        filter.SearchText.Should().BeEmpty();
        filter.RootFilterOptions.Should().Equal(FindingsFilter.AllRoots);
        filter.TemplateFilterOptions.Should().Equal(FindingsFilter.AllTemplates);
        filter.DecisionFilterOptions.Should().Equal(
            FindingsFilter.AllDecisions,
            "Keep", "Exclude", "Move to Archive", "Recycle Bin", "Delete permanently");
        filter.StatusFilterOptions.Should().Equal(
            FindingsFilter.AllStatuses,
            "Discovered", "Blocked", "Excluded", "Inaccessible",
            "Recycled", "Archived", "Removed", "Skipped", "Failed", "Cancelled");
        filter.AgeFilterOptions.Should().Equal(
            FindingsFilter.AllAges, FindingsFilter.StaleAge, FindingsFilter.RecentAge);
    }

    [Fact]
    public void Matches_accepts_rows_by_default()
    {
        var filter = new FindingsFilter();

        filter.Matches(CreateRow(Finding(@"C:\test\root\app\bin"))).Should().BeTrue();
    }

    [Fact]
    public void Root_and_template_filters_compare_case_insensitively()
    {
        var filter = new FindingsFilter();
        var row = CreateRow(Finding(@"C:\test\root\app\bin"));

        filter.RootFilter = @"C:\TEST\ROOT";
        filter.Matches(row).Should().BeTrue();
        filter.RootFilter = @"C:\other";
        filter.Matches(row).Should().BeFalse();

        filter.RootFilter = FindingsFilter.AllRoots;
        filter.TemplateFilter = ".net / c#";
        filter.Matches(row).Should().BeTrue();
        filter.TemplateFilter = "python";
        filter.Matches(row).Should().BeFalse();
    }

    [Fact]
    public void Status_filter_matches_display_labels()
    {
        var filter = new FindingsFilter();
        var discovered = CreateRow(Finding(@"C:\test\root\app\bin"));
        var blocked = CreateRow(Finding(@"C:\test\root\app\obj") with { Status = FindingStatus.Blocked });

        filter.StatusFilter = "Blocked";

        filter.Matches(discovered).Should().BeFalse();
        filter.Matches(blocked).Should().BeTrue();
    }

    [Fact]
    public void Decision_filter_matches_display_labels()
    {
        var filter = new FindingsFilter();
        var keep = CreateRow(Finding(@"C:\test\root\a\bin"));
        var recycle = CreateRow(Finding(@"C:\test\root\b\bin") with { Decision = CleanupDecision.Recycle });
        var archive = CreateRow(Finding(@"C:\test\root\c\bin") with { Decision = CleanupDecision.Archive });

        filter.DecisionFilter = "Keep";
        filter.Matches(keep).Should().BeTrue();
        filter.Matches(recycle).Should().BeFalse();
        filter.Matches(archive).Should().BeFalse();

        filter.DecisionFilter = "Recycle Bin";
        filter.Matches(keep).Should().BeFalse();
        filter.Matches(recycle).Should().BeTrue();
        filter.Matches(archive).Should().BeFalse();

        filter.DecisionFilter = "Move to Archive";
        filter.Matches(archive).Should().BeTrue();
        filter.Matches(recycle).Should().BeFalse();
    }

    [Fact]
    public void Age_filter_uses_row_staleness()
    {
        var filter = new FindingsFilter();
        var stale = CreateRow(Finding(@"C:\test\root\old\bin") with { LastWriteUtc = Now.AddDays(-60) });
        var recent = CreateRow(Finding(@"C:\test\root\new\bin") with { LastWriteUtc = Now.AddDays(-1) });

        filter.AgeFilter = FindingsFilter.StaleAge;
        filter.Matches(stale).Should().BeTrue();
        filter.Matches(recent).Should().BeFalse();

        filter.AgeFilter = FindingsFilter.RecentAge;
        filter.Matches(stale).Should().BeFalse();
        filter.Matches(recent).Should().BeTrue();
    }

    [Fact]
    public void Minimum_size_filter_uses_megabytes_and_ignores_invalid_input()
    {
        var filter = new FindingsFilter();
        var large = CreateRow(Finding(@"C:\test\root\a\bin") with { SizeBytes = 2 * 1024 * 1024 });
        var small = CreateRow(Finding(@"C:\test\root\b\bin") with { SizeBytes = 512 * 1024 });
        var unknown = CreateRow(Finding(@"C:\test\root\c\bin") with { SizeBytes = null });

        filter.MinSizeMbText = "1";
        filter.Matches(large).Should().BeTrue();
        filter.Matches(small).Should().BeFalse();
        filter.Matches(unknown).Should().BeFalse();

        filter.MinSizeMbText = "1.5";
        filter.Matches(large).Should().BeTrue();

        filter.MinSizeMbText = "abc";
        filter.Matches(small).Should().BeTrue();

        filter.MinSizeMbText = "-5";
        filter.Matches(small).Should().BeTrue();
    }

    [Fact]
    public void Search_text_matches_path_project_path_or_template_name()
    {
        var filter = new FindingsFilter();
        var row = CreateRow(Finding(@"C:\test\root\app\bin") with { ProjectPath = @"C:\test\root\app" });

        filter.SearchText = "  BIN ";
        filter.Matches(row).Should().BeTrue();
        filter.SearchText = "APP";
        filter.Matches(row).Should().BeTrue();
        filter.SearchText = ".net";
        filter.Matches(row).Should().BeTrue();
        filter.SearchText = "unrelated";
        filter.Matches(row).Should().BeFalse();
        filter.SearchText = "   ";
        filter.Matches(row).Should().BeTrue();
    }

    [Fact]
    public void Blank_filter_values_normalize_to_all()
    {
        var filter = new FindingsFilter();

        filter.RootFilter = null!;
        filter.TemplateFilter = "  ";
        filter.DecisionFilter = null!;
        filter.StatusFilter = null!;
        filter.AgeFilter = " ";

        filter.RootFilter.Should().Be(FindingsFilter.AllRoots);
        filter.TemplateFilter.Should().Be(FindingsFilter.AllTemplates);
        filter.DecisionFilter.Should().Be(FindingsFilter.AllDecisions);
        filter.StatusFilter.Should().Be(FindingsFilter.AllStatuses);
        filter.AgeFilter.Should().Be(FindingsFilter.AllAges);
    }

    [Fact]
    public void Changed_fires_only_when_a_filter_value_differs()
    {
        var filter = new FindingsFilter();
        var changes = 0;
        filter.Changed += () => changes++;

        filter.SearchText = "bin";
        filter.SearchText = "bin";
        filter.MinSizeMbText = "2";
        filter.ResetFiltersCommand.Execute(null);

        changes.Should().Be(3);
        filter.SearchText.Should().BeEmpty();
        filter.MinSizeMbText.Should().BeEmpty();
    }

    [Fact]
    public void RebuildOptions_populates_sorted_distinct_values_and_resets_missing_choices()
    {
        var filter = new FindingsFilter();
        var findings = new[]
        {
            Finding(@"C:\test\root-b\app\bin") with { RootPath = @"C:\test\root-b", TemplateName = "Z template" },
            Finding(@"C:\test\root-a\app\bin") with { RootPath = @"C:\test\root-a", TemplateName = "A template" },
            Finding(@"C:\test\root-a\app\obj") with { RootPath = @"C:\test\root-a", TemplateName = "A template" },
        };
        filter.RootFilter = @"C:\test\root-a";
        filter.TemplateFilter = "A template";

        filter.RebuildOptions(findings);

        filter.RootFilterOptions.Should().Equal(FindingsFilter.AllRoots, @"C:\test\root-a", @"C:\test\root-b");
        filter.TemplateFilterOptions.Should().Equal(FindingsFilter.AllTemplates, "A template", "Z template");
        filter.RootFilter.Should().Be(@"C:\test\root-a");
        filter.TemplateFilter.Should().Be("A template");

        filter.RebuildOptions([findings[0]]);

        filter.RootFilter.Should().Be(FindingsFilter.AllRoots);
        filter.TemplateFilter.Should().Be(FindingsFilter.AllTemplates);
        filter.RootFilterOptions.Should().Equal(FindingsFilter.AllRoots, @"C:\test\root-b");
    }

    [Fact]
    public void RebuildOptions_keeps_root_and_template_selection_through_combobox_clear_pushes()
    {
        var filter = new FindingsFilter();
        var findings = new[]
        {
            Finding(@"C:\test\root-a\app\bin") with { RootPath = @"C:\test\root-a", TemplateName = "A template" },
        };
        filter.RootFilter = @"C:\test\root-a";
        filter.TemplateFilter = "A template";
        var notified = new List<string?>();
        filter.PropertyChanged += (_, args) => notified.Add(args.PropertyName);
        filter.RootFilterOptions.CollectionChanged += (_, args) => PushComboboxClear(filter, args);
        filter.TemplateFilterOptions.CollectionChanged += (_, args) => PushComboboxClear(filter, args);

        filter.RebuildOptions(findings);

        filter.RootFilter.Should().Be(@"C:\test\root-a");
        filter.TemplateFilter.Should().Be("A template");
        notified.Should().Contain(nameof(FindingsFilter.RootFilter));
        notified.Should().Contain(nameof(FindingsFilter.TemplateFilter));

        filter.RebuildOptions([Finding(@"C:\test\root-b\app\bin") with { RootPath = @"C:\test\root-b", TemplateName = "B template" }]);

        filter.RootFilter.Should().Be(FindingsFilter.AllRoots);
        filter.TemplateFilter.Should().Be(FindingsFilter.AllTemplates);
        filter.RootFilterOptions.Should().Equal(FindingsFilter.AllRoots, @"C:\test\root-b");
        filter.TemplateFilterOptions.Should().Equal(FindingsFilter.AllTemplates, "B template");
    }

    [Fact]
    public void RebuildOptions_updates_options_incrementally_without_removing_the_all_entry()
    {
        var filter = new FindingsFilter();
        var first = Finding(@"C:\test\root-b\app\bin") with { RootPath = @"C:\test\root-b", TemplateName = "B template" };
        filter.RebuildOptions([first]);
        filter.RootFilter = @"C:\test\root-b";
        filter.TemplateFilter = "B template";
        var actions = new List<NotifyCollectionChangedAction>();
        filter.RootFilterOptions.CollectionChanged += (_, args) => actions.Add(args.Action);
        filter.TemplateFilterOptions.CollectionChanged += (_, args) => actions.Add(args.Action);

        filter.RebuildOptions(
        [
            first,
            Finding(@"C:\test\root-a\app\bin") with { RootPath = @"C:\test\root-a", TemplateName = "A template" },
        ]);

        filter.RootFilter.Should().Be(@"C:\test\root-b");
        filter.TemplateFilter.Should().Be("B template");
        filter.RootFilterOptions.Should().Equal(FindingsFilter.AllRoots, @"C:\test\root-a", @"C:\test\root-b");
        filter.TemplateFilterOptions.Should().Equal(FindingsFilter.AllTemplates, "A template", "B template");
        actions.Should().NotContain(NotifyCollectionChangedAction.Reset);
        actions.Should().NotContain(NotifyCollectionChangedAction.Remove);
    }

    [Fact]
    public void Null_or_blank_option_pushes_reannounce_the_canonical_selection()
    {
        var filter = new FindingsFilter();
        var notified = new List<string?>();
        var changes = 0;
        filter.PropertyChanged += (_, args) => notified.Add(args.PropertyName);
        filter.Changed += () => changes++;

        filter.RootFilter = null!;
        filter.TemplateFilter = "  ";

        filter.RootFilter.Should().Be(FindingsFilter.AllRoots);
        filter.TemplateFilter.Should().Be(FindingsFilter.AllTemplates);
        notified.Should().Contain(nameof(FindingsFilter.RootFilter));
        notified.Should().Contain(nameof(FindingsFilter.TemplateFilter));
        changes.Should().Be(0);
    }

    [Fact]
    public void Reset_filters_clears_the_warning_filter_and_raises_change()
    {
        var filter = new FindingsFilter();
        var changes = 0;
        filter.Changed += () => changes++;
        filter.WarningFilter = "Blocked: protected content";
        filter.DecisionFilter = "Keep";
        var notified = new List<string?>();
        filter.PropertyChanged += (_, args) => notified.Add(args.PropertyName);

        filter.ResetFiltersCommand.Execute(null);

        filter.WarningFilter.Should().BeEmpty();
        filter.DecisionFilter.Should().Be(FindingsFilter.AllDecisions);
        notified.Should().Contain(nameof(FindingsFilter.WarningFilter));
        notified.Should().Contain(nameof(FindingsFilter.DecisionFilter));
        changes.Should().Be(3);
    }

    [Fact]
    public void Matching_rows_filter_by_warning_category_and_search_matches_warning_text()
    {
        var filter = new FindingsFilter();
        var protectedRow = CreateRow(Finding(@"C:\test\root\app\bin") with
        {
            Warnings = ["Blocked: protected content (source file 'Program.cs' at 'C:\\test\\root\\app\\bin\\Program.cs')."],
        });
        var unconfirmedRow = CreateRow(Finding(@"C:\test\root\app\obj") with
        {
            Warnings = ["Unconfirmed: no project marker (*.csproj) found; inspect before acting."],
        });
        var plainRow = CreateRow(Finding(@"C:\test\root\other\out"));

        filter.WarningFilter = "Blocked: protected content";

        filter.Matches(protectedRow).Should().BeTrue();
        filter.Matches(unconfirmedRow).Should().BeFalse();
        filter.Matches(plainRow).Should().BeFalse();

        filter.WarningFilter = string.Empty;
        filter.SearchText = "no project marker";

        filter.Matches(protectedRow).Should().BeFalse();
        filter.Matches(unconfirmedRow).Should().BeTrue();
        filter.Matches(plainRow).Should().BeFalse();
    }

    [Fact]
    public void EnsureOption_adds_unseen_roots_and_templates_but_never_all_labels()
    {
        var filter = new FindingsFilter();

        filter.EnsureOption(Finding(@"C:\test\root\app\bin") with { RootPath = @"C:\test\root", TemplateName = "dotnet" });
        filter.EnsureOption(Finding(@"C:\test\root\app\obj") with { RootPath = @"C:\test\root", TemplateName = "dotnet" });
        filter.EnsureOption(Finding(@"C:\test\root\app\bin") with { RootPath = "All roots", TemplateName = "All templates" });

        filter.RootFilterOptions.Should().Equal(FindingsFilter.AllRoots, @"C:\test\root");
        filter.TemplateFilterOptions.Should().Equal(FindingsFilter.AllTemplates, "dotnet");
    }

    private static void PushComboboxClear(FindingsFilter filter, NotifyCollectionChangedEventArgs args)
    {
        if (args.Action == NotifyCollectionChangedAction.Reset)
        {
            filter.RootFilter = null!;
            filter.TemplateFilter = null!;
        }
    }

    private static Finding Finding(string path)
    {
        return new Finding
        {
            Path = path,
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Keep,
        };
    }

    private static FindingRowViewModel CreateRow(Finding finding)
    {
        return new FindingRowViewModel(
            finding,
            item => SuggestionPolicy.IsStale(item.LastWriteUtc, Now, 30),
            (_, _) => { });
    }
}
