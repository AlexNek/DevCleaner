using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class FindingsOverviewTests
{
    [Fact]
    public void Build_groups_findings_into_a_compressed_tree_ordered_by_size_with_rollups()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        var bin = Row(Finding(@"C:\test\root\app\bin", 2048));
        var obj = Row(Finding(@"C:\test\root\app\obj", 1024, confirmed: false));
        var outRow = Row(Finding(@"C:\test\root\other\proj\sub\out", 4096));

        overview.Rebuild([bin, obj, outRow]);

        var root = overview.Nodes.Should().ContainSingle().Subject;
        root.Name.Should().Be(FindingsOverviewViewModel.AllTitle);
        root.FullPath.Should().BeEmpty();
        root.Count.Should().Be(3);
        root.TotalSizeBytes.Should().Be(7168);
        root.EligibleCount.Should().Be(2);
        root.MarkedCount.Should().Be(0);

        var rootFolder = root.Children.Should().ContainSingle().Subject;
        rootFolder.Name.Should().Be(@"C:\test\root");
        rootFolder.FullPath.Should().Be(@"C:\test\root");
        rootFolder.Parent.Should().BeSameAs(root);
        rootFolder.SummaryText.Should().Be("3 findings · 7.0 KB · 2 eligible");

        rootFolder.Children.Select(child => child.Name).Should().Equal(@"other\proj\sub\out", "app");
        var chain = rootFolder.Children[0];
        chain.FullPath.Should().Be(@"C:\test\root\other\proj\sub\out");
        chain.DirectRows.Should().Equal(outRow);
        chain.Children.Should().BeEmpty();

        var app = rootFolder.Children[1];
        app.FullPath.Should().Be(@"C:\test\root\app");
        app.Children.Select(child => child.Name).Should().Equal("bin", "obj");
        app.Children[0].DirectRows.Should().Equal(bin);
        app.Children[0].Parent.Should().BeSameAs(app);

        overview.TotalCountText.Should().Be("3");
        overview.TotalSizeText.Should().Be("7.0 KB");
        overview.EligibleCountText.Should().Be("2");
        overview.EligibleSizeText.Should().Be("6.0 KB");
        overview.MarkedCountText.Should().Be("0");
        overview.MarkedSizeText.Should().Be("0 B");
        overview.StaleCountText.Should().Be("0");
        overview.StaleSizeText.Should().Be("0 B");
    }

    [Fact]
    public void Selecting_a_node_scopes_rows_updates_the_header_and_raises_the_callback_once()
    {
        var notifications = 0;
        var overview = new FindingsOverviewViewModel(() => notifications++);
        var bin = Row(Finding(@"C:\test\root\app\bin", 2048));
        var obj = Row(Finding(@"C:\test\root\app\obj", 1024, confirmed: false));
        var outRow = Row(Finding(@"C:\test\root\other\proj\sub\out", 4096));
        overview.Rebuild([bin, obj, outRow]);
        notifications.Should().Be(0);
        overview.SelectedGroup.Should().BeSameAs(overview.Nodes[0]);

        var rootFolder = overview.Nodes[0].Children[0];
        var app = rootFolder.Children[1];
        overview.Nodes[0].IsSelected = false;
        app.IsSelected = true;

        notifications.Should().Be(1);
        overview.SelectedGroup.Should().BeSameAs(app);
        overview.SelectedTitle.Should().Be("app");
        overview.SelectedSummary.Should().Be("2 findings · 3.0 KB · 1 eligible · 0 marked for action (0 B)");
        overview.InScope(bin).Should().BeTrue();
        overview.InScope(obj).Should().BeTrue();
        overview.InScope(outRow).Should().BeFalse();

        app.IsSelected = false;
        app.IsSelected = true;
        notifications.Should().Be(1);

        var chain = rootFolder.Children[0];
        app.IsSelected = false;
        chain.IsSelected = true;

        notifications.Should().Be(2);
        overview.InScope(outRow).Should().BeTrue();
        overview.InScope(bin).Should().BeFalse();

        overview.Nodes[0].IsSelected = true;
        notifications.Should().Be(3);
        overview.InScope(bin).Should().BeTrue();
        overview.InScope(outRow).Should().BeTrue();
    }

    [Fact]
    public void Rebuild_preserves_selection_and_expansion_by_path_and_falls_back_to_the_root()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        var bin = Row(Finding(@"C:\test\root\app\bin", 2048));
        var obj = Row(Finding(@"C:\test\root\app\obj", 1024));
        overview.Rebuild([bin, obj]);
        var rootFolder = overview.Nodes[0].Children[0];
        var app = rootFolder.Children[0];
        app.IsExpanded = true;
        app.IsSelected = true;

        var added = Row(Finding(@"C:\test\root\app\new\bin", 512));
        overview.Rebuild([bin, obj, added]);

        overview.SelectedGroup.Should().NotBeNull();
        var selected = overview.SelectedGroup!;
        selected.FullPath.Should().Be(@"C:\test\root\app");
        selected.Name.Should().Be("app");
        selected.IsSelected.Should().BeTrue();
        selected.IsExpanded.Should().BeTrue();
        selected.Count.Should().Be(3);
        overview.Nodes[0].IsExpanded.Should().BeTrue();
        overview.Nodes[0].Children[0].IsExpanded.Should().BeTrue();

        overview.Rebuild([Row(Finding(@"C:\test\root\other\out", 256))]);
        overview.SelectedGroup!.FullPath.Should().BeEmpty();
        overview.SelectedGroup.Name.Should().Be(FindingsOverviewViewModel.AllTitle);
        overview.SelectedTitle.Should().Be(FindingsOverviewViewModel.AllTitle);
        overview.SelectedGroup.IsSelected.Should().BeTrue();
    }

    [Fact]
    public void Refresh_rollups_updates_tree_counts_kpi_totals_and_selected_header()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        var first = Row(Finding(@"C:\test\root\app\bin", 2048));
        var second = Row(Finding(@"C:\test\root\app\obj", 1024));
        overview.Rebuild([first, second]);
        var app = overview.Nodes[0].Children[0].Children[0];

        first.UpdateFinding(first.Finding with { Decision = CleanupDecision.Recycle });
        overview.RefreshRollups();

        app.MarkedCount.Should().Be(1);
        app.MarkedSizeBytes.Should().Be(2048);
        app.SummaryText.Should().Be("2 findings · 3.0 KB · 2 eligible · 1 marked");
        overview.MarkedCountText.Should().Be("1");
        overview.MarkedSizeText.Should().Be("2.0 KB");
        overview.SelectedSummary.Should().Be("2 findings · 3.0 KB · 2 eligible · 1 marked for action (2.0 KB)");

        first.UpdateFinding(first.Finding with { Decision = CleanupDecision.Keep });
        overview.RefreshRollups();

        app.MarkedCount.Should().Be(0);
        overview.MarkedCountText.Should().Be("0");
        overview.MarkedSizeText.Should().Be("0 B");
    }

    [Fact]
    public void Header_groups_warnings_by_category_with_finding_counts()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        var bin = Row(Finding(
            @"C:\test\root\app\bin",
            2048,
            warnings:
            [
                "Blocked: protected content (source file 'A.cs' at 'C:\\test\\root\\app\\bin\\A.cs').",
                "Blocked: protected content (project/solution file 'Directory.Build.props' at 'C:\\test\\root\\app\\bin\\Directory.Build.props').",
            ]));
        var obj = Row(Finding(
            @"C:\test\root\app\obj",
            1024,
            warnings: ["Blocked: protected content (project/solution file 'Directory.Build.props' at 'C:\\test\\root\\app\\obj\\Directory.Build.props')."]));
        var outRow = Row(Finding(
            @"C:\test\root\other\out",
            512,
            warnings: ["Blocked: reparse point (reparse point 'C:\\test\\root\\other\\out\\link')."]));
        overview.Rebuild([bin, obj, outRow]);

        overview.SelectedWarningsText.Should().Be(
            "Warnings — 3 findings with warnings, 2 categories. Click a warning to filter the rows.");
        overview.HasSelectedWarnings.Should().BeTrue();
        overview.HasMoreWarnings.Should().BeFalse();
        overview.WarningCategories.Should().HaveCount(2);
        var protectedCategory = overview.WarningCategories[0];
        protectedCategory.Key.Should().Be("Blocked: protected content");
        protectedCategory.Text.Should().Be("Blocked: protected content");
        protectedCategory.FindingCount.Should().Be(2);
        protectedCategory.Label.Should().Be("Blocked: protected content — 2");
        protectedCategory.ToolTip.Should().Contain("Example:").And.Contain("source file 'A.cs'");
        var reparseCategory = overview.WarningCategories[1];
        reparseCategory.Key.Should().Be("Blocked: reparse point");
        reparseCategory.FindingCount.Should().Be(1);

        var app = overview.Nodes[0].Children[0].Children
            .First(node => node.FullPath.Equals(@"C:\test\root\app", StringComparison.OrdinalIgnoreCase));
        app.IsSelected = true;

        overview.SelectedWarningsText.Should().Be(
            "Warnings — 2 findings with warnings, 1 category. Click a warning to filter the rows.");
        overview.WarningCategories.Should().ContainSingle();
        overview.WarningCategories[0].FindingCount.Should().Be(2);
        overview.HasMoreWarnings.Should().BeFalse();
    }

    [Fact]
    public void Header_groups_unconfirmed_warnings_under_their_prefix_and_strips_the_long_explanation()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        var first = Row(Finding(
            @"C:\test\root\app\bin",
            2048,
            confirmed: false,
            warnings: ["Unconfirmed: no project marker (*.csproj) found; this folder may belong to a different layout — inspect before acting."]));
        var second = Row(Finding(
            @"C:\test\root\other\out",
            512,
            confirmed: false,
            warnings: ["Unconfirmed: no project marker (*.csproj) found; this folder may belong to a different layout — inspect before acting."]));
        overview.Rebuild([first, second]);

        var category = overview.WarningCategories.Should().ContainSingle().Subject;
        category.Text.Should().Be("Unconfirmed: no project marker (*.csproj) found");
        category.FindingCount.Should().Be(2);
        category.Label.Should().Be("Unconfirmed: no project marker (*.csproj) found — 2");
        category.ToolTip.Should().Contain("inspect before acting");
        overview.SelectedWarningsText.Should().Be(
            "Warnings — 2 findings with warnings, 1 category. Click a warning to filter the rows.");
    }

    [Fact]
    public void Header_groups_mixed_and_unverified_output_warnings_into_named_categories()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        var mixed = Row(Finding(
            @"C:\test\root\app\dist",
            2048,
            warnings:
            [
                "Mixed content: generated build files (for example 'index-a1b2c3d4.js') are mixed with hand-written files (for example 'package.json'). Check the folder yourself before removing it.",
            ]));
        var unverified = Row(Finding(
            @"C:\test\root\other\out",
            512,
            warnings: ["No build output recognized: 'release.zip' does not look like a generated file. Check the folder yourself before removing it."]));
        overview.Rebuild([mixed, unverified]);

        overview.WarningCategories.Select(category => category.Key)
            .Should().Equal("Mixed content", "No build output recognized");
        var mixedCategory = overview.WarningCategories.Single(category => category.Key == "Mixed content");
        mixedCategory.Text.Should().Be("Mixed content");
        mixedCategory.FindingCount.Should().Be(1);
        mixedCategory.Label.Should().Be("Mixed content — 1");
        mixedCategory.ToolTip.Should().Contain("index-a1b2c3d4.js");
        var unverifiedCategory = overview.WarningCategories
            .Single(category => category.Key == "No build output recognized");
        unverifiedCategory.Text.Should().Be("No build output recognized");
        unverifiedCategory.FindingCount.Should().Be(1);
    }

    [Fact]
    public void Header_banner_caps_warning_categories_and_resets_expansion_when_the_group_changes()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        var blocked = Row(Finding(@"C:\test\root\app\bin", 2048, warnings: ["W1", "W2", "W3"]));
        var other = Row(Finding(@"C:\test\root\other\out", 512, warnings: ["Other warning"]));
        overview.Rebuild([blocked, other]);

        overview.SelectedWarningsText.Should().Be(
            "Warnings — 2 findings with warnings, 4 categories. Click a warning to filter the rows.");
        overview.HasMoreWarnings.Should().BeTrue();
        overview.IsWarningsExpanded.Should().BeFalse();
        overview.WarningCategories.Select(category => category.Text).Should().Equal("Other warning", "W1");

        overview.IsWarningsExpanded = true;
        overview.WarningCategories.Select(category => category.Text)
            .Should().Equal("Other warning", "W1", "W2", "W3");

        var rootFolder = overview.Nodes[0].Children[0];
        var binNode = rootFolder.Children
            .First(node => node.FullPath.Equals(@"C:\test\root\app\bin", StringComparison.OrdinalIgnoreCase));
        overview.Nodes[0].IsSelected = false;
        binNode.IsSelected = true;

        overview.IsWarningsExpanded.Should().BeFalse();
        overview.HasMoreWarnings.Should().BeTrue();
        overview.SelectedWarningsText.Should().Be(
            "Warnings — 1 finding with warnings, 3 categories. Click a warning to filter the rows.");
        overview.WarningCategories.Select(category => category.Text).Should().Equal("W1", "W2");

        var otherNode = rootFolder.Children
            .First(node => node.FullPath.Equals(@"C:\test\root\other\out", StringComparison.OrdinalIgnoreCase));
        binNode.IsSelected = false;
        otherNode.IsSelected = true;

        overview.HasMoreWarnings.Should().BeFalse();
        overview.SelectedWarningsText.Should().Be(
            "Warnings — 1 finding with warnings, 1 category. Click a warning to filter the rows.");
        overview.WarningCategories.Select(category => category.Label).Should().Equal("Other warning — 1");
    }

    [Fact]
    public void Header_has_no_warning_banner_when_the_selected_group_has_no_warnings()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        overview.Rebuild([Row(Finding(@"C:\test\root\app\bin", 2048))]);

        overview.SelectedWarningsText.Should().BeEmpty();
        overview.HasSelectedWarnings.Should().BeFalse();
        overview.HasMoreWarnings.Should().BeFalse();
        overview.IsWarningsExpanded.Should().BeFalse();
        overview.WarningCategories.Should().BeEmpty();
    }

    [Fact]
    public void Active_warning_filter_highlights_the_matching_category_chip()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        overview.Rebuild(
        [
            Row(Finding(@"C:\test\root\app\bin", 2048, warnings: ["W1", "Blocked: protected content (source file 'A.cs' at 'C:\\a\\A.cs')."])),
        ]);
        overview.IsWarningsExpanded = true;

        overview.SetActiveWarningFilter("Blocked: protected content");

        overview.HasActiveWarningFilter.Should().BeTrue();
        overview.ActiveWarningFilterText.Should().Be("Filtered by warning: Blocked: protected content — 1");
        overview.WarningCategories.Single(category => category.Key == "Blocked: protected content").IsActive.Should().BeTrue();
        overview.WarningCategories.Single(category => category.Key == "W1").IsActive.Should().BeFalse();

        overview.SetActiveWarningFilter(string.Empty);

        overview.HasActiveWarningFilter.Should().BeFalse();
        overview.ActiveWarningFilterText.Should().BeEmpty();
        overview.WarningCategories.Should().OnlyContain(category => !category.IsActive);
    }

    [Fact]
    public void Warning_filter_chip_toggles_the_visible_rows_and_search_matches_warning_text()
    {
        var (vm, _) = CreateViewModel();
        vm.SetFindings(
        [
            Finding(
                @"C:\test\root\app\bin",
                2048,
                warnings: ["Blocked: protected content (source file 'Program.cs' at 'C:\\test\\root\\app\\bin\\Program.cs')."]),
            Finding(
                @"C:\test\root\app\obj",
                1024,
                warnings: ["Unconfirmed: no project marker (*.csproj) found; this folder may belong to a different layout — inspect before acting."]),
            Finding(@"C:\test\root\other\out", 512),
        ]);
        vm.Overview.IsWarningsExpanded = true;
        var protectedChip = vm.Overview.WarningCategories.Single(category => category.Key == "Blocked: protected content");
        var unconfirmedChip = vm.Overview.WarningCategories.Single(category => category.Text.StartsWith("Unconfirmed:"));

        vm.ToggleWarningFilterCommand.Execute(protectedChip.Key);

        vm.VisibleFindings.Select(row => row.Path).Should().Equal(@"C:\test\root\app\bin");
        vm.Filter.WarningFilter.Should().Be("Blocked: protected content");
        vm.Overview.HasActiveWarningFilter.Should().BeTrue();
        vm.Overview.WarningCategories.Single(category => category.Key == protectedChip.Key).IsActive.Should().BeTrue();

        vm.ToggleWarningFilterCommand.Execute(protectedChip.Key);

        vm.Filter.WarningFilter.Should().BeEmpty();
        vm.VisibleFindings.Should().HaveCount(3);
        vm.Overview.HasActiveWarningFilter.Should().BeFalse();

        vm.Filter.SearchText = "no project marker";
        vm.VisibleFindings.Select(row => row.Path).Should().Equal(@"C:\test\root\app\obj");
        vm.Filter.SearchText = string.Empty;

        vm.Filter.WarningFilter = unconfirmedChip.Key;
        vm.VisibleFindings.Select(row => row.Path).Should().Equal(@"C:\test\root\app\obj");

        vm.ClearWarningFilterCommand.Execute(null);
        vm.Filter.WarningFilter.Should().BeEmpty();
        vm.VisibleFindings.Should().HaveCount(3);

        vm.Filter.WarningFilter = protectedChip.Key;
        vm.Filter.ResetFiltersCommand.Execute(null);
        vm.Filter.WarningFilter.Should().BeEmpty();
        vm.VisibleFindings.Should().HaveCount(3);
    }

    [Fact]
    public void Rows_expose_a_warning_indicator_with_the_full_warning_text_as_tooltip()
    {
        var none = Row(Finding(@"C:\test\root\app\bin", 2048));
        var one = Row(Finding(@"C:\test\root\app\obj", 1024, confirmed: false, warnings: ["Unconfirmed: no project marker (*.csproj) found; inspect before acting."]));
        var two = Row(Finding(@"C:\test\root\other\out", 512, warnings: ["W1", "W2"]));

        none.WarningCount.Should().Be(0);
        none.WarningsBadgeText.Should().BeEmpty();
        one.WarningCount.Should().Be(1);
        one.WarningsBadgeText.Should().Be("1 warning");
        two.WarningCount.Should().Be(2);
        two.WarningsBadgeText.Should().Be("2 warnings");
        two.WarningsText.Should().Be("W1 | W2");
    }

    [Fact]
    public void Summary_strip_uses_the_same_grouped_number_format_as_the_overview()
    {
        var (vm, _) = CreateViewModel();
        vm.SetFindings(Enumerable.Range(0, 1234).Select(index => Finding($@"C:\test\root\app{index}\bin", 1024)));

        vm.Overview.TotalCountText.Should().Be(1234.ToString("N0"));
        vm.SummaryText.Should().StartWith(
            $"{1234:N0} findings ({1234:N0} listed) | 0 rows selected | 0 marked for action, 0 B | ");
    }

    [Fact]
    public void Notify_rows_changed_rebuilds_immediately_up_to_the_limit_and_throttles_above_it()
    {
        var overview = new FindingsOverviewViewModel(() => { });
        var rows = Enumerable.Range(0, 3).Select(index => Row(Finding($@"C:\test\root\app{index}\bin", 128))).ToList();
        overview.Rebuild(rows);

        rows.Add(Row(Finding(@"C:\test\root\app3\bin", 128)));
        overview.NotifyRowsChanged(rows).Should().BeTrue();
        overview.Nodes[0].Count.Should().Be(4);

        var large = Enumerable.Range(0, 200).Select(index => Row(Finding($@"C:\test\root\app{index}\bin", 64))).ToList();
        overview.Rebuild(large);
        var builtRoot = overview.Nodes[0];
        builtRoot.Count.Should().Be(200);
        overview.TotalCountText.Should().Be("200");

        var throttled = 0;
        for (var i = 200; i < 299; i++)
        {
            large.Add(Row(Finding($@"C:\test\root\app{i}\bin", 64)));
            if (!overview.NotifyRowsChanged(large))
            {
                throttled++;
            }
        }

        throttled.Should().Be(99);
        overview.Nodes[0].Should().BeSameAs(builtRoot);
        overview.Nodes[0].Count.Should().Be(200);

        large.Add(Row(Finding(@"C:\test\root\app299\bin", 64)));
        overview.NotifyRowsChanged(large).Should().BeTrue();
        overview.Nodes[0].Should().NotBeSameAs(builtRoot);
        overview.Nodes[0].Count.Should().Be(300);
        overview.TotalCountText.Should().Be("300");
    }

    [Fact]
    public void Stale_totals_follow_the_row_stale_evaluation()
    {
        var stale = false;
        var row = new FindingRowViewModel(
            Finding(@"C:\test\root\app\bin", 2048), _ => stale, (_, _) => { });
        var overview = new FindingsOverviewViewModel(() => { });
        overview.Rebuild([row]);

        overview.StaleCountText.Should().Be("0");
        overview.StaleSizeText.Should().Be("0 B");

        stale = true;
        overview.RefreshRollups();

        overview.StaleCountText.Should().Be("1");
        overview.StaleSizeText.Should().Be("2.0 KB");
    }

    [Fact]
    public void Stale_tile_label_explains_the_age_threshold_in_plain_words()
    {
        var threshold = 1095;
        var overview = new FindingsOverviewViewModel(() => { }, () => threshold);

        overview.StaleLabelText.Should().Be("STALE — NOT MODIFIED 3+ YEARS");
        overview.StaleToolTipText.Should().Contain("3+ years").And.Contain("1095 days");

        threshold = 90;
        overview.StaleLabelText.Should().Be("STALE — NOT MODIFIED 3+ MONTHS");

        threshold = 0;
        overview.StaleLabelText.Should().Be("STALE — OFF");
        overview.StaleToolTipText.Should().Contain("Staleness is off");

        var (vm, _) = CreateViewModel();
        vm.Overview.StaleLabelText.Should().Be("STALE — NOT MODIFIED 1+ MONTH");
    }

    [Fact]
    public void Eligible_tooltip_explains_eligibility_criteria_and_points_to_the_decision_filter()
    {
        var overview = new FindingsOverviewViewModel(() => { });

        overview.EligibleToolTipText.Should().Contain("Recycle Bin or Move to Archive").And.Contain("Decision filter");
        overview.EligibleToolTipText.Should().Contain("Mark all eligible");
    }

    [Fact]
    public void Marked_tooltip_explains_marked_for_action_and_points_to_cleanup()
    {
        var overview = new FindingsOverviewViewModel(() => { });

        overview.MarkedToolTipText.Should().Contain("Clean up marked").And.Contain("separate, temporary selection");
    }

    [Fact]
    public void Selected_group_scopes_visible_rows_and_filters_within_the_group()
    {
        var (vm, _) = CreateViewModel();
        vm.SetFindings(
        [
            Finding(@"C:\test\root\app\bin", 2048),
            Finding(@"C:\test\root\app\obj", 1024),
            Finding(@"C:\test\root\other\out", 512),
        ]);

        var root = vm.Overview.Nodes[0];
        var app = root.Children[0].Children
            .First(node => node.FullPath.Equals(@"C:\test\root\app", StringComparison.OrdinalIgnoreCase));
        root.IsSelected = false;
        app.IsSelected = true;

        vm.VisibleFindings.Select(row => row.Path).Should().Equal(@"C:\test\root\app\bin", @"C:\test\root\app\obj");
        vm.SummaryText.Should().Be(
            "3 findings (2 listed) | 0 rows selected | 0 marked for action, 0 B | "
            + "Nested findings are covered by their outer folder and never counted twice.");

        vm.Filter.SearchText = "obj";

        vm.VisibleFindings.Select(row => row.Path).Should().Equal(@"C:\test\root\app\obj");
        vm.Overview.TotalCountText.Should().Be("3");
        vm.Overview.Nodes[0].Count.Should().Be(3);

        vm.Filter.SearchText = "out";
        vm.VisibleFindings.Should().BeEmpty();

        vm.Filter.ResetFiltersCommand.Execute(null);
        vm.VisibleFindings.Should().HaveCount(2);

        app.IsSelected = false;
        root.IsSelected = true;
        vm.VisibleFindings.Should().HaveCount(3);
    }

    [Fact]
    public void Select_all_eligible_and_deselect_all_apply_only_to_the_selected_group()
    {
        var (vm, statuses) = CreateViewModel();
        vm.SetFindings(
        [
            Finding(@"C:\test\root\app\bin", 2048),
            Finding(@"C:\test\root\app\obj", 1024, confirmed: false),
            Finding(@"C:\test\root\other\out", 4096),
        ]);
        var root = vm.Overview.Nodes[0];
        var app = root.Children[0].Children
            .First(node => node.FullPath.Equals(@"C:\test\root\app", StringComparison.OrdinalIgnoreCase));
        root.IsSelected = false;
        app.IsSelected = true;

        vm.SelectAllEligibleCommand.Execute(null);

        vm.GetFindings().Single(finding => finding.Path == @"C:\test\root\app\bin").Decision
            .Should().Be(CleanupDecision.Recycle);
        vm.GetFindings().Single(finding => finding.Path == @"C:\test\root\other\out").Decision
            .Should().Be(CleanupDecision.Keep);
        statuses.Last().Should().Be(
            "Marked 1 of 2 listed findings for action with their suggested decision; warnings remain visible. "
            + "1 stayed as they were (no Recycle/Archive suggestion): use the Decision filter to review them.");
        vm.Overview.MarkedCountText.Should().Be("1");
        app.MarkedCount.Should().Be(1);

        vm.DeselectAllCommand.Execute(null);

        vm.GetFindings().Single(finding => finding.Path == @"C:\test\root\app\bin").Decision
            .Should().Be(CleanupDecision.Keep);
        vm.Overview.MarkedCountText.Should().Be("0");
        statuses.Last().Should().Be("Reset the listed findings back to Keep; excluded findings stay excluded.");
    }

    [Fact]
    public void Row_decision_changes_refresh_tree_rollups_and_header()
    {
        var (vm, _) = CreateViewModel();
        vm.SetFindings([Finding(@"C:\test\root\app\bin", 2048), Finding(@"C:\test\root\app\obj", 1024)]);
        var app = vm.Overview.Nodes[0].Children[0].Children
            .First(node => node.FullPath.Equals(@"C:\test\root\app", StringComparison.OrdinalIgnoreCase));
        app.IsSelected = true;
        var row = vm.VisibleFindings.Single(candidate => candidate.Path == @"C:\test\root\app\bin");

        row.Decision = CleanupDecision.Recycle;

        app.MarkedCount.Should().Be(1);
        vm.Overview.MarkedCountText.Should().Be("1");
        vm.Overview.MarkedSizeText.Should().Be("2.0 KB");
        vm.Overview.SelectedSummary.Should().Be("2 findings · 3.0 KB · 2 eligible · 1 marked for action (2.0 KB)");

        row.Decision = CleanupDecision.Keep;

        app.MarkedCount.Should().Be(0);
        vm.Overview.MarkedCountText.Should().Be("0");
    }

    private static FindingRowViewModel Row(Finding finding)
    {
        return new FindingRowViewModel(finding, _ => false, (_, _) => { });
    }

    private static Finding Finding(
        string path,
        long sizeBytes,
        bool confirmed = true,
        IReadOnlyList<string>? warnings = null)
    {
        return new Finding
        {
            Path = path,
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsConfirmed = confirmed,
            Warnings = warnings ?? [],
            SizeBytes = sizeBytes,
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Keep,
        };
    }

    private static (FindingsViewModel ViewModel, List<string> Statuses) CreateViewModel()
    {
        var profileStore = new InMemoryProfileStore();
        var profile = new Profile { Id = "p1", Name = "Default", AllowPermanentDeletion = true };
        profileStore.SaveProfile(profile);
        var fileSystem = new FakeFileSystem();
        var shell = new FakeShellService();
        var rules = InMemoryRuleStore.WithDotnetAndRules();
        var investigate = new InvestigateHandler(fileSystem, shell, rules);
        var statuses = new List<string>();
        var coordinator = new FindingsDecisionCoordinator(
            new DecideHandler(profileStore),
            () => profile,
            updated => profile = updated,
            statuses.Add);
        var viewModel = new FindingsViewModel(
            investigate,
            new FakeDialogService(),
            (finding, applyDecision) => new InvestigationViewModel(finding, investigate, applyDecision),
            (selectionChanged, ageThresholdDays) => new FindingsOverviewViewModel(selectionChanged, ageThresholdDays),
            coordinator,
            () => 30,
            new FindingsChartsViewModel(ChartPalette.Light));
        return (viewModel, statuses);
    }
}
