using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class FindingsViewModelTests
{
    private const string SummaryTail = "Nested findings are covered by their outer folder and never counted twice.";

    [Fact]
    public void SetFindings_populates_rows_options_and_summary()
    {
        var harness = new ViewModelHarness();
        var first = Finding(@"C:\test\root\app\bin") with { Decision = CleanupDecision.Recycle, SizeBytes = 2048 };
        var second = Finding(@"C:\test\root\app\obj");

        harness.ViewModel.SetFindings([first, second]);

        harness.ViewModel.TotalCount.Should().Be(2);
        harness.ViewModel.VisibleFindings.Select(row => row.Path).Should()
            .Equal(@"C:\test\root\app\bin", @"C:\test\root\app\obj");
        harness.ViewModel.SummaryText.Should().Be(
            $"2 findings (2 listed) | 0 rows selected | 1 marked for action, 2.0 KB | {SummaryTail}");
        harness.ViewModel.Filter.RootFilterOptions.Should().Equal(FindingsFilter.AllRoots, @"C:\test\root");
        harness.ViewModel.Filter.TemplateFilterOptions.Should().Equal(FindingsFilter.AllTemplates, ".NET / C#");
    }

    [Fact]
    public void Summary_text_ignores_actionable_decisions_on_finished_findings()
    {
        var harness = new ViewModelHarness();
        var recycled = Finding(@"C:\test\root\app\bin") with
        {
            Decision = CleanupDecision.Recycle,
            Status = FindingStatus.Recycled,
            SizeBytes = 1024,
        };

        harness.ViewModel.SetFindings([recycled]);

        harness.ViewModel.SummaryText.Should().Be(
            $"1 findings (1 listed) | 0 rows selected | 0 marked for action, 0 B | {SummaryTail}");
    }

    [Fact]
    public void UpsertFinding_keeps_visible_rows_in_sync_with_the_active_filter()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.Filter.StatusFilter = "Blocked";

        var blocked = Finding(@"C:\test\root\a\bin") with { Status = FindingStatus.Blocked };
        vm.UpsertFinding(blocked);
        vm.TotalCount.Should().Be(1);
        vm.VisibleFindings.Select(row => row.Path).Should().Equal(blocked.Path);
        vm.Filter.RootFilterOptions.Should().Contain(@"C:\test\root");

        var discovered = Finding(@"C:\test\root\b\bin") with { TemplateName = "Other template" };
        vm.UpsertFinding(discovered);
        vm.TotalCount.Should().Be(2);
        vm.VisibleFindings.Select(row => row.Path).Should().Equal(blocked.Path);
        vm.Filter.TemplateFilterOptions.Should().Contain("Other template");

        vm.UpsertFinding(discovered with { Status = FindingStatus.Blocked });
        vm.TotalCount.Should().Be(2);
        vm.VisibleFindings.Should().HaveCount(2);

        vm.UpsertFinding(blocked with { Status = FindingStatus.Discovered, SizeBytes = 4096 });
        vm.TotalCount.Should().Be(2);
        vm.VisibleFindings.Should().ContainSingle(row => row.Path == discovered.Path);
        vm.VisibleFindings[0].Finding.Status.Should().Be(FindingStatus.Blocked);
    }

    [Fact]
    public void UpsertFinding_updates_existing_row_by_path_case_insensitively()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        var finding = Finding(@"C:\test\root\app\bin") with { Decision = CleanupDecision.Recycle, SizeBytes = 2048 };
        vm.SetFindings([finding]);

        vm.UpsertFinding(finding with { Path = @"C:\TEST\ROOT\app\bin", SizeBytes = 4096 });

        vm.TotalCount.Should().Be(1);
        vm.VisibleFindings.Should().ContainSingle();
        vm.VisibleFindings[0].SizeText.Should().Be("4.0 KB");
        vm.SummaryText.Should().Be(
            $"1 findings (1 listed) | 0 rows selected | 1 marked for action, 4.0 KB | {SummaryTail}");
    }

    [Fact]
    public void Filter_changes_rebuild_visible_rows_and_clear_a_filtered_selection()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\app\bin"), Finding(@"C:\test\root\app\obj")]);
        vm.SelectedFinding = vm.VisibleFindings[0];

        vm.Filter.SearchText = "obj";

        vm.VisibleFindings.Select(row => row.Path).Should().Equal(@"C:\test\root\app\obj");
        vm.SelectedFinding.Should().BeNull();
        vm.TotalCount.Should().Be(2);
        vm.SummaryText.Should().Be(
            $"2 findings (1 listed) | 0 rows selected | 0 marked for action, 0 B | {SummaryTail}");

        vm.Filter.ResetFiltersCommand.Execute(null);

        vm.VisibleFindings.Should().HaveCount(2);
    }

    [Fact]
    public void Selection_and_row_decisions_update_the_summary()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\app\bin") with { SizeBytes = 2048 }, Finding(@"C:\test\root\app\obj")]);
        var rows = vm.VisibleFindings.ToList();

        vm.SetSelection(rows);
        vm.SummaryText.Should().Be(
            $"2 findings (2 listed) | 2 rows selected | 0 marked for action, 0 B | {SummaryTail}");

        rows[0].Decision = CleanupDecision.Recycle;

        rows[0].Finding.Decision.Should().Be(CleanupDecision.Recycle);
        vm.GetFindings()[0].Decision.Should().Be(CleanupDecision.Recycle);
        vm.SummaryText.Should().Be(
            $"2 findings (2 listed) | 2 rows selected | 1 marked for action, 2.0 KB | {SummaryTail}");
        harness.Statuses.Should().Equal(@"'C:\test\root\app\bin' marked as Recycle Bin.");
    }

    [Fact]
    public void Row_decision_to_exclude_persists_the_profile_update()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\app\bin")]);
        var row = vm.VisibleFindings[0];

        row.Decision = CleanupDecision.Exclude;

        row.Finding.Decision.Should().Be(CleanupDecision.Exclude);
        row.StatusText.Should().Be("Excluded");
        harness.UpdatedProfiles.Should().ContainSingle().Which.Exclusions.Should().Contain(@"C:\test\root\app\bin");
        harness.Statuses.Should().Equal(@"'C:\test\root\app\bin' marked as Exclude.");
    }

    [Fact]
    public void Denied_row_decision_keeps_the_previous_value_and_reports_the_rejection()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        var blocked = Finding(@"C:\test\root\blocked\bin") with
        {
            ContainsProtectedContent = true,
            ProtectedContentDetail = "protected",
            Status = FindingStatus.Blocked,
        };
        vm.SetFindings([blocked]);
        var row = vm.VisibleFindings[0];
        var reason = DecisionPolicy.Validate(blocked, CleanupDecision.Recycle, true).Reason;

        row.Decision = CleanupDecision.Recycle;

        row.Decision.Should().Be(CleanupDecision.Keep);
        row.DecisionText.Should().Be("Keep");
        harness.Statuses.Should().Equal($"Decision rejected for '{blocked.Path}': {reason}");
    }

    [Fact]
    public void Apply_bulk_command_updates_selected_rows_through_the_coordinator()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\a\bin"), Finding(@"C:\test\root\b\bin")]);

        vm.ApplyBulkCommand.CanExecute(CleanupDecision.Archive).Should().BeFalse();

        vm.SetSelection(vm.VisibleFindings.ToList());
        vm.ApplyBulkCommand.CanExecute(CleanupDecision.Archive).Should().BeTrue();
        vm.ApplyBulkCommand.Execute(CleanupDecision.Archive);

        vm.GetFindings().Select(finding => finding.Decision).Should().Equal(CleanupDecision.Archive, CleanupDecision.Archive);
        vm.VisibleFindings.Select(row => row.DecisionText).Should().Equal("Move to Archive", "Move to Archive");
        harness.Statuses.Last().Should().Be("Applied 'Move to Archive' to 2 of 2 selected findings.");
        vm.SummaryText.Should().Be(
            $"2 findings (2 listed) | 2 rows selected | 2 marked for action, 0 B | {SummaryTail}");
    }

    [Fact]
    public void Bulk_decision_command_is_disabled_again_when_the_selection_is_cleared_or_replaced()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\a\bin")]);
        vm.SetSelection(vm.VisibleFindings.ToList());
        vm.ApplyBulkCommand.CanExecute(CleanupDecision.Recycle).Should().BeTrue();

        vm.SetSelection([]);
        vm.ApplyBulkCommand.CanExecute(CleanupDecision.Recycle).Should().BeFalse();

        vm.SetSelection(vm.VisibleFindings.ToList());
        vm.SetFindings([Finding(@"C:\test\root\b\bin")]);
        vm.ApplyBulkCommand.CanExecute(CleanupDecision.Recycle).Should().BeFalse();
    }

    [Fact]
    public void Select_all_shown_command_requests_row_selection_only_while_rows_are_listed()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        var requests = 0;
        vm.SelectAllShownRequested += () => requests++;

        vm.SelectAllShownCommand.CanExecute(null).Should().BeFalse();

        vm.SetFindings([Finding(@"C:\test\root\app\bin")]);
        vm.SelectAllShownCommand.CanExecute(null).Should().BeTrue();

        vm.SelectAllShownCommand.Execute(null);
        requests.Should().Be(1);

        vm.Filter.SearchText = "missing";
        vm.SelectAllShownCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Selection_is_pruned_when_a_selected_row_is_filtered_out()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        var bin = Finding(@"C:\test\root\app\bin");
        var obj = Finding(@"C:\test\root\app\obj");
        vm.SetFindings([bin, obj]);
        vm.SetSelection(vm.VisibleFindings.ToList());

        vm.Filter.SearchText = "obj";
        vm.ApplyBulkCommand.Execute(CleanupDecision.Archive);

        vm.GetFindings().Single(finding => finding.Path == bin.Path).Decision.Should().Be(CleanupDecision.Keep);
        vm.GetFindings().Single(finding => finding.Path == obj.Path).Decision.Should().Be(CleanupDecision.Archive);
        harness.Statuses.Last().Should().Be("Applied 'Move to Archive' to 1 of 1 selected findings.");
    }

    [Fact]
    public void Select_all_eligible_and_deselect_all_commands_update_rows()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        var eligible = Finding(@"C:\test\root\app\bin") with
        {
            IsConfirmed = true,
            SuggestedDecision = CleanupDecision.Recycle,
            Warnings = ["Build outputs may be regenerated."],
        };
        var unconfirmed = Finding(@"C:\test\root\app\obj") with { IsConfirmed = false };
        vm.SetFindings([eligible, unconfirmed]);

        vm.SelectAllEligibleCommand.Execute(null);

        vm.GetFindings()[0].Decision.Should().Be(CleanupDecision.Recycle);
        vm.GetFindings()[0].Warnings.Should().Equal("Build outputs may be regenerated.");
        vm.GetFindings()[1].Decision.Should().Be(CleanupDecision.Keep);
        harness.Statuses.Last().Should().Be(
            "Marked 1 of 2 listed findings for action with their suggested decision; warnings remain visible. "
            + "1 stayed as they were (no Recycle/Archive suggestion): use the Decision filter to review them.");

        vm.DeselectAllCommand.Execute(null);

        vm.GetFindings()[0].Decision.Should().Be(CleanupDecision.Keep);
        vm.VisibleFindings[0].DecisionText.Should().Be("Keep");
        harness.Statuses.Last().Should().Be("Reset the listed findings back to Keep; excluded findings stay excluded.");
    }

    [Fact]
    public void Keep_marked_finding_is_never_changed_to_recycle_in_bulk_but_can_be_changed_individually()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        var kept = Finding(@"C:\test\root\legacy\packages") with
        {
            IsConfirmed = true,
            SuggestedDecision = CleanupDecision.Keep,
        };
        var marked = Finding(@"C:\test\root\app\bin") with
        {
            IsConfirmed = true,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Recycle,
        };
        vm.SetFindings([kept, marked]);

        vm.Filter.DecisionFilter = "Keep";

        vm.VisibleFindings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\root\legacy\packages");

        vm.SetSelection(vm.VisibleFindings.ToList());
        vm.ApplyBulkCommand.Execute(CleanupDecision.Recycle);

        vm.GetFindings().Single(finding => finding.Path == @"C:\test\root\legacy\packages").Decision
            .Should().Be(CleanupDecision.Keep);
        harness.Statuses.Last().Should().Be(
            @"Nothing was applied: the selected finding was denied, first: C:\test\root\legacy\packages: "
            + "Marked Keep — a Keep-marked finding cannot be changed to Recycle Bin or Delete permanently in bulk; change it individually.");

        vm.VisibleFindings.Single().Decision = CleanupDecision.Recycle;

        vm.GetFindings().Single(finding => finding.Path == @"C:\test\root\legacy\packages").Decision
            .Should().Be(CleanupDecision.Recycle);
        vm.VisibleFindings.Should().BeEmpty();
    }

    [Fact]
    public void Reviewing_a_decision_from_the_chart_opens_the_table_filtered_to_it_without_changing_the_view_preference()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        var kept = Finding(@"C:\test\root\legacy\packages") with { SuggestedDecision = CleanupDecision.Keep };
        var marked = Finding(@"C:\test\root\app\bin") with { Decision = CleanupDecision.Recycle };
        vm.SetFindings([kept, marked]);
        var preferenceChanges = 0;
        vm.ViewPreferenceChanged += () => preferenceChanges++;

        vm.ReviewDecisionCommand.Execute("Keep");

        vm.Filter.DecisionFilter.Should().Be("Keep");
        vm.ShowCharts.Should().BeFalse();
        vm.ShowTableView.Should().BeTrue();
        vm.VisibleFindings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\root\legacy\packages");
        preferenceChanges.Should().Be(0);
        harness.Statuses.Last().Should().Be(
            "Showing 1 findings at Keep — a Keep mark is never changed to Recycle Bin or Delete permanently in bulk; change each finding's Decision individually.");

        vm.ShowCharts = true;

        vm.ShowCharts.Should().BeTrue();
        vm.Filter.DecisionFilter.Should().Be(FindingsFilter.AllDecisions);
        vm.VisibleFindings.Should().HaveCount(2);
        preferenceChanges.Should().Be(1);
        harness.Statuses.Last().Should().Be("Back to the chart overview; Decision filter reset to all decisions.");

        vm.ReviewDecisionCommand.Execute(null);

        vm.Filter.DecisionFilter.Should().Be(FindingsFilter.AllDecisions);
        vm.ShowCharts.Should().BeTrue();
    }

    [Fact]
    public void Returning_to_the_chart_keeps_a_decision_filter_changed_manually_in_the_table()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings(
        [
            Finding(@"C:\test\root\legacy\packages") with { SuggestedDecision = CleanupDecision.Keep },
            Finding(@"C:\test\root\app\bin") with { Decision = CleanupDecision.Recycle },
        ]);

        vm.ReviewDecisionCommand.Execute("Keep");
        vm.Filter.DecisionFilter = "Recycle Bin";
        vm.ShowCharts = true;

        vm.ShowCharts.Should().BeTrue();
        vm.Filter.DecisionFilter.Should().Be("Recycle Bin");
        vm.VisibleFindings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\root\app\bin");
        harness.Statuses.Should().NotContain("Back to the chart overview; Decision filter reset to all decisions.");
    }

    [Fact]
    public void Reset_filters_ends_the_decision_review_so_returning_to_the_chart_keeps_the_reset_filter()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\legacy\packages") with { SuggestedDecision = CleanupDecision.Keep }]);

        vm.ReviewDecisionCommand.Execute("Keep");
        vm.Filter.ResetFiltersCommand.Execute(null);
        vm.ShowCharts = true;

        vm.ShowCharts.Should().BeTrue();
        vm.Filter.DecisionFilter.Should().Be(FindingsFilter.AllDecisions);
        harness.Statuses.Should().NotContain("Back to the chart overview; Decision filter reset to all decisions.");
    }

    [Fact]
    public void RefreshStale_reapplies_the_age_filter_after_a_threshold_change()
    {
        var harness = new ViewModelHarness { AgeThresholdDays = 30 };
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\old\bin") with { LastWriteUtc = DateTime.UtcNow.AddDays(-60) }]);
        vm.Filter.AgeFilter = FindingsFilter.StaleAge;
        vm.VisibleFindings.Should().ContainSingle();

        harness.AgeThresholdDays = 365;
        vm.RefreshStale();

        vm.VisibleFindings.Should().BeEmpty();
        vm.TotalCount.Should().Be(1);
    }

    [Fact]
    public void Charts_view_defaults_to_on_and_raises_the_preference_change_only_when_the_view_changes()
    {
        var vm = new ViewModelHarness().ViewModel;
        vm.ShowCharts.Should().BeTrue();
        var changes = 0;
        vm.ViewPreferenceChanged += () => changes++;

        vm.ShowCharts = false;
        vm.ShowCharts = false;

        changes.Should().Be(1);
        vm.ShowCharts.Should().BeFalse();

        vm.ShowCharts = true;

        changes.Should().Be(2);
    }

    [Fact]
    public void Table_view_choice_inverts_the_chart_view_and_notifies_the_switch()
    {
        var vm = new ViewModelHarness().ViewModel;
        var raised = new List<string?>();
        var changes = 0;
        vm.ViewPreferenceChanged += () => changes++;
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.ShowTableView.Should().BeFalse();

        vm.ShowTableView = false;
        changes.Should().Be(0);

        vm.ShowTableView = true;

        vm.ShowCharts.Should().BeFalse();
        vm.ShowTableView.Should().BeTrue();
        changes.Should().Be(1);
        raised.Should().Contain(nameof(FindingsViewModel.ShowTableView));

        raised.Clear();
        vm.ShowCharts = true;

        vm.ShowTableView.Should().BeFalse();
        changes.Should().Be(2);
        raised.Should().Contain(nameof(FindingsViewModel.ShowTableView));
    }

    [Fact]
    public void Investigate_command_resolves_an_explicit_selected_or_first_multi_selected_target()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\a\bin"), Finding(@"C:\test\root\b\obj")]);
        var rows = vm.VisibleFindings.ToList();

        vm.InvestigateCommand.Execute(rows[0]);
        vm.SelectedFinding = rows[1];
        vm.InvestigateCommand.Execute(null);
        vm.SelectedFinding = null;
        vm.SetSelection([rows[0]]);
        vm.InvestigateCommand.Execute(null);
        vm.SetSelection([]);
        vm.InvestigateCommand.Execute(null);

        harness.Dialogs.Investigations.Select(window => window.FolderPath).Should().Equal(
            rows[0].Path, rows[1].Path, rows[0].Path);
        harness.Dialogs.Investigations[0].TemplateName.Should().Be(".NET / C#");
    }

    [Fact]
    public void Investigation_decision_updates_the_row_and_persists_exclusions()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        var finding = Finding(@"C:\test\root\app\bin");
        vm.SetFindings([finding]);
        var row = vm.VisibleFindings[0];
        var mutations = 0;
        vm.FindingsMutated += () => mutations++;

        vm.InvestigateCommand.Execute(row);
        var investigation = harness.Dialogs.Investigations.Should().ContainSingle().Subject;
        investigation.ExcludeCommand.Execute(null);

        row.Finding.Decision.Should().Be(CleanupDecision.Exclude);
        row.StatusText.Should().Be("Excluded");
        investigation.DecisionText.Should().Be("Exclude");
        investigation.VerdictText.Should().Be("Suggested: Recycle Bin · Current decision: Exclude");
        harness.Profile.Exclusions.Should().Contain(finding.Path);
        harness.Statuses.Last().Should().Be(@"'C:\test\root\app\bin' marked as Exclude.");
        mutations.Should().Be(1);
    }

    [Fact]
    public void Open_containing_folder_command_calls_the_shell_and_reports_failures()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\app\bin")]);
        var row = vm.VisibleFindings[0];

        vm.OpenContainingFolderCommand.Execute(row);
        harness.Shell.OpenedContainers.Should().Equal(@"C:\test\root\app\bin");

        harness.Shell.FailureMessage = "boom";
        vm.OpenContainingFolderCommand.Execute(row);
        harness.Statuses.Last().Should().Be("Could not open folder: boom");

        vm.SetSelection([]);
        vm.SelectedFinding = null;
        harness.Shell.FailureMessage = null;
        vm.OpenContainingFolderCommand.Execute(null);
        harness.Shell.OpenedContainers.Should().HaveCount(1);
    }

    [Fact]
    public void Row_actions_are_enabled_only_while_a_row_resolves()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\a\bin"), Finding(@"C:\test\root\b\obj")]);
        var rows = vm.VisibleFindings.ToList();

        vm.InvestigateCommand.CanExecute(null).Should().BeFalse();
        vm.OpenContainingFolderCommand.CanExecute(null).Should().BeFalse();
        vm.InvestigateCommand.CanExecute(rows[0]).Should().BeTrue();

        vm.SelectedFinding = rows[1];
        vm.InvestigateCommand.CanExecute(null).Should().BeTrue();
        vm.OpenContainingFolderCommand.CanExecute(null).Should().BeTrue();

        vm.SelectedFinding = null;
        vm.InvestigateCommand.CanExecute(null).Should().BeFalse();

        vm.SetSelection([rows[0]]);
        vm.OpenContainingFolderCommand.CanExecute(null).Should().BeTrue();

        vm.SetSelection([]);
        vm.InvestigateCommand.CanExecute(null).Should().BeFalse();
        vm.OpenContainingFolderCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Row_actions_without_a_target_report_that_a_row_must_be_selected()
    {
        var harness = new ViewModelHarness();
        var vm = harness.ViewModel;
        vm.SetFindings([Finding(@"C:\test\root\a\bin")]);

        vm.InvestigateCommand.Execute(null);
        vm.OpenContainingFolderCommand.Execute(null);

        harness.Dialogs.Investigations.Should().BeEmpty();
        harness.Shell.OpenedContainers.Should().BeEmpty();
        harness.Statuses.Should().Equal(
            "Select a finding row in the findings table first — Investigate and Open containing folder act on the selected row.",
            "Select a finding row in the findings table first — Investigate and Open containing folder act on the selected row.");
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

    private sealed class ViewModelHarness
    {
        public ViewModelHarness()
        {
            Profile = new Profile { Id = "p1", Name = "Default", AllowPermanentDeletion = true };
            ProfileStore.SaveProfile(Profile);
            var investigateHandler = new InvestigateHandler(FileSystem, Shell, Rules);
            var coordinator = new FindingsDecisionCoordinator(
                new DecideHandler(ProfileStore),
                () => Profile,
                updated =>
                {
                    UpdatedProfiles.Add(updated);
                    Profile = updated;
                },
                message => Statuses.Add(message));
            ViewModel = new FindingsViewModel(
                investigateHandler,
                Dialogs,
                (finding, applyDecision) => new InvestigationViewModel(finding, investigateHandler, applyDecision),
                (selectionChanged, ageThresholdDays) => new FindingsOverviewViewModel(selectionChanged, ageThresholdDays),
                coordinator,
                () => AgeThresholdDays,
                new FindingsChartsViewModel(ChartPalette.Light));
        }

        public InMemoryProfileStore ProfileStore { get; } = new();

        public InMemoryRuleStore Rules { get; } = InMemoryRuleStore.WithDotnetAndRules();

        public FakeFileSystem FileSystem { get; } = new();

        public FakeShellService Shell { get; } = new();

        public FakeDialogService Dialogs { get; } = new();

        public List<string> Statuses { get; } = [];

        public List<Profile> UpdatedProfiles { get; } = [];

        public int AgeThresholdDays { get; set; } = 30;

        public Profile Profile { get; private set; }

        public FindingsViewModel ViewModel { get; }
    }
}
