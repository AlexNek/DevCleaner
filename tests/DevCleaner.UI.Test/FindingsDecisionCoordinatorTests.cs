using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using DevCleaner.UI.Test.Fakes;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class FindingsDecisionCoordinatorTests
{
    [Fact]
    public void Apply_without_profile_reports_and_returns_original_finding()
    {
        var harness = new CoordinatorHarness(profile: null);
        var finding = Finding(@"C:\test\root\bin");

        var result = harness.Coordinator.Apply(finding, CleanupDecision.Recycle);

        result.Should().BeSameAs(finding);
        harness.Statuses.Should().Equal("Select a profile before deciding.");
        harness.Updated.Should().BeEmpty();
    }

    [Fact]
    public void Apply_denied_reports_rejection_and_returns_original_finding()
    {
        var harness = new CoordinatorHarness();
        var blocked = Finding(@"C:\test\root\bin") with
        {
            ContainsProtectedContent = true,
            ProtectedContentDetail = @"project file 'App.csproj' at 'C:\test\root\bin\App.csproj'",
            Status = FindingStatus.Blocked,
        };
        var reason = DecisionPolicy.Validate(blocked, CleanupDecision.Recycle, false).Reason;

        var result = harness.Coordinator.Apply(blocked, CleanupDecision.Recycle);

        result.Should().BeSameAs(blocked);
        harness.Statuses.Should().Equal($"Decision rejected for '{blocked.Path}': {reason}");
        harness.Updated.Should().BeEmpty();
    }

    [Fact]
    public void Apply_success_updates_finding_and_reports_label()
    {
        var harness = new CoordinatorHarness();
        var finding = Finding(@"C:\test\root\bin");

        var result = harness.Coordinator.Apply(finding, CleanupDecision.Recycle);

        result.Decision.Should().Be(CleanupDecision.Recycle);
        harness.Statuses.Should().Equal(@"'C:\test\root\bin' marked as Recycle Bin.");
        harness.Updated.Should().BeEmpty();
    }

    [Fact]
    public void Apply_exclude_persists_profile_and_reports_profile_update()
    {
        var harness = new CoordinatorHarness();
        var finding = Finding(@"C:\test\root\bin");

        var result = harness.Coordinator.Apply(finding, CleanupDecision.Exclude);

        result.Decision.Should().Be(CleanupDecision.Exclude);
        result.Status.Should().Be(FindingStatus.Excluded);
        harness.Updated.Should().ContainSingle().Which.Exclusions.Should().Contain(@"C:\test\root\bin");
        harness.Store.SavedProfiles.Last().Exclusions.Should().Contain(@"C:\test\root\bin");
        harness.Statuses.Should().Equal(@"'C:\test\root\bin' marked as Exclude.");
    }

    [Fact]
    public void ApplyBulk_with_empty_targets_reports_and_returns_same_list()
    {
        var harness = new CoordinatorHarness();
        IReadOnlyList<Finding> targets = [];

        var result = harness.Coordinator.ApplyBulk(targets, CleanupDecision.Recycle);

        result.Should().BeSameAs(targets);
        harness.Statuses.Should().Equal("Select one or more findings in the list for a bulk decision.");
    }

    [Fact]
    public void ApplyBulk_without_profile_reports_and_returns_targets()
    {
        var harness = new CoordinatorHarness(profile: null);
        IReadOnlyList<Finding> targets = [Finding(@"C:\test\root\bin")];

        var result = harness.Coordinator.ApplyBulk(targets, CleanupDecision.Recycle);

        result.Should().BeSameAs(targets);
        harness.Statuses.Should().Equal("Select a profile before deciding.");
    }

    [Fact]
    public void ApplyBulk_applies_to_all_allowed_targets()
    {
        var harness = new CoordinatorHarness();
        var targets = new List<Finding>
        {
            Finding(@"C:\test\root\a\bin") with { Decision = CleanupDecision.Archive },
            Finding(@"C:\test\root\b\obj") with { Decision = CleanupDecision.Archive },
        };

        var result = harness.Coordinator.ApplyBulk(targets, CleanupDecision.Recycle);

        result.Select(finding => finding.Decision).Should().Equal(CleanupDecision.Recycle, CleanupDecision.Recycle);
        harness.Statuses.Should().Equal("Applied 'Recycle Bin' to 2 of 2 selected findings.");
        harness.Updated.Should().BeEmpty();
    }

    [Fact]
    public void ApplyBulk_reports_when_the_selected_findings_already_have_the_decision()
    {
        var harness = new CoordinatorHarness();
        var targets = new List<Finding>
        {
            Finding(@"C:\test\root\a\bin") with { Decision = CleanupDecision.Recycle },
            Finding(@"C:\test\root\b\bin") with { Decision = CleanupDecision.Recycle },
        };

        var result = harness.Coordinator.ApplyBulk(targets, CleanupDecision.Recycle);

        result.Should().OnlyContain(finding => finding.Decision == CleanupDecision.Recycle);
        harness.Statuses.Should().Equal("All 2 selected findings are already marked as 'Recycle Bin'; nothing changed.");

        harness.Coordinator.ApplyBulk([targets[0]], CleanupDecision.Recycle);

        harness.Statuses.Last().Should().Be("The selected finding is already marked as 'Recycle Bin'; nothing changed.");
    }

    [Fact]
    public void ApplyBulk_reports_partial_application_and_first_denied_reason()
    {
        var harness = new CoordinatorHarness();
        var allowed = Finding(@"C:\test\root\a\bin") with { Decision = CleanupDecision.Archive };
        var blocked = Finding(@"C:\test\root\b\bin") with
        {
            ContainsProtectedContent = true,
            ProtectedContentDetail = "protected",
            Status = FindingStatus.Blocked,
        };
        var reason = DecisionPolicy.Validate(blocked, CleanupDecision.Recycle, false).Reason;

        var result = harness.Coordinator.ApplyBulk([allowed, blocked], CleanupDecision.Recycle);

        result[0].Decision.Should().Be(CleanupDecision.Recycle);
        result[1].Should().BeSameAs(blocked);
        harness.Statuses.Should().Equal(
            $"Applied 'Recycle Bin' to 1 of 2 selected findings. 1 denied, first: {blocked.Path}: {reason}");
    }

    [Fact]
    public void ApplyBulk_reports_when_every_selected_finding_is_marked_keep()
    {
        var harness = new CoordinatorHarness();
        var targets = new List<Finding> { Finding(@"C:\test\root\a\bin"), Finding(@"C:\test\root\b\bin") };

        var result = harness.Coordinator.ApplyBulk(targets, CleanupDecision.Recycle);

        result.Should().Equal(targets);
        harness.Statuses.Should().Equal(
            @"Nothing was applied: all 2 selected findings were denied, first: C:\test\root\a\bin: "
            + "Marked Keep — a Keep-marked finding cannot be changed to Recycle Bin or Delete permanently in bulk; change it individually.");
    }

    [Fact]
    public void ApplyBulk_exclude_persists_exclusions_and_reports_profile_update()
    {
        var harness = new CoordinatorHarness();
        var targets = new List<Finding> { Finding(@"C:\test\root\a\bin"), Finding(@"C:\test\root\b\bin") };

        var result = harness.Coordinator.ApplyBulk(targets, CleanupDecision.Exclude);

        result.Should().OnlyContain(finding => finding.Decision == CleanupDecision.Exclude);
        harness.Updated.Should().ContainSingle().Which.Exclusions.Should().HaveCount(2);
        harness.Statuses.Should().Equal("Applied 'Exclude' to 2 of 2 selected findings.");
    }

    [Fact]
    public void SelectAllEligible_selects_only_eligible_findings_and_reports()
    {
        var harness = new CoordinatorHarness();
        var eligible = Finding(@"C:\test\root\app\bin") with
        {
            IsConfirmed = true,
            SuggestedDecision = CleanupDecision.Recycle,
            Warnings = ["Keep visible"],
        };
        var unconfirmed = Finding(@"C:\test\root\app\obj") with { IsConfirmed = false };
        var blocked = Finding(@"C:\test\root\blocked\bin") with { Status = FindingStatus.Blocked };

        var result = harness.Coordinator.SelectAllEligible([eligible, unconfirmed, blocked]);

        result[0].Decision.Should().Be(CleanupDecision.Recycle);
        result[0].Warnings.Should().Equal("Keep visible");
        result[1].Decision.Should().Be(CleanupDecision.Keep);
        result[2].Decision.Should().Be(CleanupDecision.Keep);
        harness.Statuses.Should().Equal(
            "Marked 1 of 3 listed findings for action with their suggested decision; warnings remain visible. "
            + "2 stayed as they were (no Recycle/Archive suggestion): use the Decision filter to review them.");
    }

    [Fact]
    public void SelectAllEligible_reports_when_no_shown_finding_has_a_suggestion()
    {
        var harness = new CoordinatorHarness();
        var unconfirmed = Finding(@"C:\test\root\app\obj") with { IsConfirmed = false };
        var blocked = Finding(@"C:\test\root\blocked\bin") with { Status = FindingStatus.Blocked };

        var result = harness.Coordinator.SelectAllEligible([unconfirmed, blocked]);

        result.Should().OnlyContain(finding => finding.Decision == CleanupDecision.Keep);
        harness.Statuses.Should().Equal(
            "No listed findings have a Recycle Bin or Move to Archive suggestion to mark; nothing was marked. "
            + "Select rows in the table and apply a decision to change them.");
    }

    [Fact]
    public void SelectAllEligible_omits_the_skipped_note_when_every_shown_finding_is_eligible()
    {
        var harness = new CoordinatorHarness();
        var eligible = Finding(@"C:\test\root\app\bin") with
        {
            IsConfirmed = true,
            SuggestedDecision = CleanupDecision.Recycle,
        };

        var result = harness.Coordinator.SelectAllEligible([eligible]);

        result[0].Decision.Should().Be(CleanupDecision.Recycle);
        harness.Statuses.Should().Equal("Marked 1 of 1 listed findings for action with their suggested decision; warnings remain visible.");
    }

    [Fact]
    public void DeselectAll_resets_discoverable_findings_to_keep_and_reports()
    {
        var harness = new CoordinatorHarness();
        var selected = Finding(@"C:\test\root\a\bin") with { Decision = CleanupDecision.Recycle };
        var excluded = Finding(@"C:\test\root\b\bin") with
        {
            Decision = CleanupDecision.Exclude,
            Status = FindingStatus.Excluded,
        };

        var result = harness.Coordinator.DeselectAll([selected, excluded]);

        result[0].Decision.Should().Be(CleanupDecision.Keep);
        result[1].Decision.Should().Be(CleanupDecision.Exclude);
        harness.Statuses.Should().Equal("Reset the listed findings back to Keep; excluded findings stay excluded.");
    }

    [Fact]
    public void ReportStatus_forwards_the_message()
    {
        var harness = new CoordinatorHarness();

        harness.Coordinator.ReportStatus("hello");

        harness.Statuses.Should().Equal("hello");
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

    private sealed class CoordinatorHarness
    {
        public CoordinatorHarness()
            : this(new Profile { Id = "p1", Name = "Default" })
        {
        }

        public CoordinatorHarness(Profile? profile)
        {
            Profile = profile;
            Coordinator = new FindingsDecisionCoordinator(
                new DecideHandler(Store),
                () => Profile,
                updated =>
                {
                    Updated.Add(updated);
                    Profile = updated;
                },
                message => Statuses.Add(message));
        }

        public InMemoryProfileStore Store { get; } = new();

        public List<string> Statuses { get; } = [];

        public List<Profile> Updated { get; } = [];

        public Profile? Profile { get; private set; }

        public FindingsDecisionCoordinator Coordinator { get; }
    }
}
