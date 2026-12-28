using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class DisplayFormatTests
{
    [Fact]
    public void Bytes_formats_binary_units_and_em_dash_for_null()
    {
        DisplayFormat.Bytes(null).Should().Be("—");
        DisplayFormat.Bytes(0).Should().Be("0 B");
        DisplayFormat.Bytes(1023).Should().Be("1023 B");
        DisplayFormat.Bytes(1024).Should().Be("1.0 KB");
        DisplayFormat.Bytes(1536).Should().Be("1.5 KB");
        DisplayFormat.Bytes(1024L * 1024).Should().Be("1.0 MB");
        DisplayFormat.Bytes(1024L * 1024 * 1024).Should().Be("1.0 GB");
        DisplayFormat.Bytes(1024L * 1024 * 1024 * 1024).Should().Be("1.0 TB");
    }

    [Fact]
    public void Age_formats_coarse_age_and_handles_null_and_future()
    {
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

        DisplayFormat.Age(null, now).Should().Be("—");
        DisplayFormat.Age(now.AddHours(-12), now).Should().Be("< 1 day");
        DisplayFormat.Age(now.AddDays(1), now).Should().Be("< 1 day");
        DisplayFormat.Age(now.AddDays(-5), now).Should().Be("5 days");
        DisplayFormat.Age(now.AddDays(-59), now).Should().Be("59 days");
        DisplayFormat.Age(now.AddDays(-60), now).Should().Be("2 months");
        DisplayFormat.Age(now.AddDays(-400), now).Should().Be("13.1 months");
        DisplayFormat.Age(now.AddDays(-730), now).Should().Be("2 years");
    }

    [Fact]
    public void AgeThreshold_formats_whole_years_months_and_days()
    {
        DisplayFormat.AgeThreshold(1).Should().Be("1+ day");
        DisplayFormat.AgeThreshold(45).Should().Be("45+ days");
        DisplayFormat.AgeThreshold(30).Should().Be("1+ month");
        DisplayFormat.AgeThreshold(90).Should().Be("3+ months");
        DisplayFormat.AgeThreshold(365).Should().Be("1+ year");
        DisplayFormat.AgeThreshold(1095).Should().Be("3+ years");
    }

    [Fact]
    public void Duration_formats_seconds_minutes_and_hours()
    {
        DisplayFormat.Duration(TimeSpan.FromMilliseconds(-250)).Should().Be("0.0 s");
        DisplayFormat.Duration(TimeSpan.FromMilliseconds(400)).Should().Be("0.4 s");
        DisplayFormat.Duration(TimeSpan.FromSeconds(12.34)).Should().Be("12.3 s");
        DisplayFormat.Duration(TimeSpan.FromSeconds(60)).Should().Be("1 min 00 s");
        DisplayFormat.Duration(TimeSpan.FromSeconds(125)).Should().Be("2 min 05 s");
        DisplayFormat.Duration(new TimeSpan(1, 1, 5)).Should().Be("1 h 01 min");
    }

    [Fact]
    public void LocalTime_formats_local_time_or_em_dash()
    {
        var utc = new DateTime(2025, 6, 1, 12, 34, 56, DateTimeKind.Utc);

        DisplayFormat.LocalTime(null).Should().Be("—");
        DisplayFormat.LocalTime(utc).Should().Be(utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
    }

    [Fact]
    public void Decision_labels_cover_all_decisions()
    {
        DisplayFormat.DecisionLabel(CleanupDecision.Keep).Should().Be("Keep");
        DisplayFormat.DecisionLabel(CleanupDecision.Exclude).Should().Be("Exclude");
        DisplayFormat.DecisionLabel(CleanupDecision.Archive).Should().Be("Move to Archive");
        DisplayFormat.DecisionLabel(CleanupDecision.Recycle).Should().Be("Recycle Bin");
        DisplayFormat.DecisionLabel(CleanupDecision.DeletePermanently).Should().Be("Delete permanently");
    }

    [Fact]
    public void Status_labels_cover_all_statuses()
    {
        DisplayFormat.StatusLabel(FindingStatus.Discovered).Should().Be("Discovered");
        DisplayFormat.StatusLabel(FindingStatus.Blocked).Should().Be("Blocked");
        DisplayFormat.StatusLabel(FindingStatus.Excluded).Should().Be("Excluded");
        DisplayFormat.StatusLabel(FindingStatus.Inaccessible).Should().Be("Inaccessible");
        DisplayFormat.StatusLabel(FindingStatus.Recycled).Should().Be("Recycled");
        DisplayFormat.StatusLabel(FindingStatus.Archived).Should().Be("Archived");
        DisplayFormat.StatusLabel(FindingStatus.Removed).Should().Be("Removed");
        DisplayFormat.StatusLabel(FindingStatus.Skipped).Should().Be("Skipped");
        DisplayFormat.StatusLabel(FindingStatus.Failed).Should().Be("Failed");
        DisplayFormat.StatusLabel(FindingStatus.Cancelled).Should().Be("Cancelled");
    }

    [Fact]
    public void Outcome_labels_cover_all_outcomes()
    {
        DisplayFormat.OutcomeLabel(ActionOutcome.Recycled).Should().Be("Recycled");
        DisplayFormat.OutcomeLabel(ActionOutcome.Moved).Should().Be("Moved");
        DisplayFormat.OutcomeLabel(ActionOutcome.Removed).Should().Be("Removed");
        DisplayFormat.OutcomeLabel(ActionOutcome.Skipped).Should().Be("Skipped");
        DisplayFormat.OutcomeLabel(ActionOutcome.Failed).Should().Be("Failed");
        DisplayFormat.OutcomeLabel(ActionOutcome.Cancelled).Should().Be("Cancelled");
    }

    [Fact]
    public void Options_expose_display_order()
    {
        DecisionOption.All.Select(option => option.Label).Should().Equal(
            "Keep", "Exclude", "Move to Archive", "Recycle Bin", "Delete permanently");
        DecisionOption.All.Select(option => option.Value).Should().Equal(
            CleanupDecision.Keep,
            CleanupDecision.Exclude,
            CleanupDecision.Archive,
            CleanupDecision.Recycle,
            CleanupDecision.DeletePermanently);
        ScopeOption.All.Select(option => option.Label).Should().Equal(
            "Direct child of a project folder", "Any descendant inside a project");
        ScopeOption.All.Select(option => option.Value).Should().Equal(
            TemplateScope.DirectProjectChild, TemplateScope.DescendantsWithinProject);
    }
}
