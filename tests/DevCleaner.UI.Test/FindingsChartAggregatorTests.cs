using DevCleaner.Domain;
using DevCleaner.UI.Services;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class FindingsChartAggregatorTests
{
    [Fact]
    public void SpaceByTemplate_groups_sums_sizes_largest_first_and_folds_the_tail_into_Other()
    {
        var rows = new[]
        {
            Row(@"C:\test\root\a\bin", ".NET bin/obj", 300),
            Row(@"C:\test\root\b\bin", ".NET bin/obj", 200),
            Row(@"C:\test\root\c\out", "Generic output", 400),
            Row(@"C:\test\root\d\out", "Generic output", 100),
            Row(@"C:\test\root\e\node_modules", "JS node_modules", 250),
        };

        var slices = FindingsChartAggregator.SpaceByTemplate(rows, maxGroups: 2);

        slices.Should().Equal(
            new FindingChartSlice(".NET bin/obj", ".NET bin/obj", 500, 2),
            new FindingChartSlice("Generic output", "Generic output", 500, 2),
            new FindingChartSlice("Other", "Other", 250, 1));
    }

    [Fact]
    public void SpaceByTemplate_uses_unknown_label_and_zero_for_unmeasured_findings()
    {
        var rows = new[]
        {
            Row(@"C:\test\root\a\bin", "   ", null),
            Row(@"C:\test\root\b\bin", "Python caches", 0),
        };

        var slices = FindingsChartAggregator.SpaceByTemplate(rows);

        slices.Should().Equal(
            new FindingChartSlice("Python caches", "Python caches", 0, 1),
            new FindingChartSlice("Unknown", "Unknown", 0, 1));
    }

    [Fact]
    public void ByDecision_counts_rows_in_fixed_decision_order_and_omits_empty_decisions()
    {
        var rows = new[]
        {
            Row(@"C:\test\root\a", "t", 1, CleanupDecision.Recycle),
            Row(@"C:\test\root\b", "t", 1, CleanupDecision.Keep),
            Row(@"C:\test\root\c", "t", 1, CleanupDecision.Recycle),
            Row(@"C:\test\root\d", "t", 1, CleanupDecision.Archive),
        };

        var slices = FindingsChartAggregator.ByDecision(rows);

        slices.Select(slice => (slice.Key, slice.Label, slice.Count)).Should().Equal(
            ("Keep", "Keep", 1),
            ("Archive", "Move to Archive", 1),
            ("Recycle", "Recycle Bin", 2));
    }

    [Fact]
    public void Charts_view_model_rebuilds_series_for_the_rows_it_is_given()
    {
        var charts = new FindingsChartsViewModel(ChartPalette.Light);
        charts.HasFindings.Should().BeFalse();
        charts.HasDecisionBreakdown.Should().BeFalse();

        charts.Update([Row(@"C:\test\root\a\bin", ".NET bin/obj", 1024, CleanupDecision.Recycle)]);

        charts.HasFindings.Should().BeTrue();
        charts.HasDecisionBreakdown.Should().BeFalse();
        charts.SpaceByTemplateSeries.Should().ContainSingle();
        charts.SpaceByTemplateYAxes.Should().ContainSingle().Which.Labels.Should().Equal(".NET bin/obj");
        charts.DecisionSeries.Should().ContainSingle().Which.Name.Should().Be("Recycle Bin");

        charts.Update(
        [
            Row(@"C:\test\root\a\bin", ".NET bin/obj", 1024, CleanupDecision.Recycle),
            Row(@"C:\test\root\b\obj", ".NET bin/obj", 512, CleanupDecision.Keep),
        ]);

        charts.HasDecisionBreakdown.Should().BeTrue();
        charts.DecisionSeries.Should().HaveCount(2);
        var slices = charts.DecisionSeries.Cast<PieSeries<int>>().ToArray();
        slices.Select(series => ((SolidColorPaint)series.Fill!).Color)
            .Should().Equal(new SKColor(162, 169, 179), new SKColor(135, 189, 159));
        slices.Select(series => (SolidColorPaint)series.Fill!)
            .Should().OnlyContain(fill => fill.Color.Alpha == 255 && fill.IsAntialias);
        slices.Select(series => (SolidColorPaint)series.Stroke!)
            .Should().OnlyContain(stroke => stroke.Color == SKColors.White && stroke.StrokeThickness == 1);

        charts.Update([]);
        charts.HasFindings.Should().BeFalse();
        charts.HasDecisionBreakdown.Should().BeFalse();
    }

    [Fact]
    public void Charts_view_model_exposes_a_clickable_decision_legend_matching_the_donut()
    {
        var charts = new FindingsChartsViewModel(ChartPalette.Light);
        charts.DecisionLegend.Should().BeEmpty();

        charts.Update(
        [
            Row(@"C:\test\root\a\packages", "NuGet packages", 1024, CleanupDecision.Keep),
            Row(@"C:\test\root\b\bin", ".NET bin/obj", 2048, CleanupDecision.Recycle),
            Row(@"C:\test\root\c\bin", ".NET bin/obj", 2048, CleanupDecision.Recycle),
        ]);

        charts.DecisionLegend.Select(item => (item.Label, item.Count, item.CountText, item.Swatch)).Should().Equal(
            ("Keep", 1, "1", "#A2A9B3"),
            ("Recycle Bin", 2, "2", "#87BD9F"));
        charts.DecisionLegend[0].AutomationName.Should().Be("Keep: 1 finding");
        charts.DecisionLegend[1].AutomationName.Should().Be("Recycle Bin: 2 findings");

        charts.Update([]);
        charts.DecisionLegend.Should().BeEmpty();
    }

    [Fact]
    public void Decision_legend_is_empty_while_the_donut_is_hidden()
    {
        var charts = new FindingsChartsViewModel(ChartPalette.Light);
        var keep = Row(@"C:\test\root\a\packages", "NuGet packages", 1024, CleanupDecision.Keep);
        var recycle = Row(@"C:\test\root\b\bin", ".NET bin/obj", 2048, CleanupDecision.Recycle);

        charts.Update([keep]);
        charts.HasDecisionBreakdown.Should().BeFalse();
        charts.DecisionLegend.Should().BeEmpty();

        charts.Update([keep, recycle]);
        charts.HasDecisionBreakdown.Should().BeTrue();
        charts.DecisionLegend.Should().HaveCount(2);

        charts.Update([keep]);
        charts.HasDecisionBreakdown.Should().BeFalse();
        charts.DecisionLegend.Should().BeEmpty();
    }

    private static FindingRowViewModel Row(
        string path,
        string templateName,
        long? sizeBytes,
        CleanupDecision decision = CleanupDecision.Keep)
    {
        var finding = new Finding
        {
            Path = path,
            RootPath = @"C:\test\root",
            TemplateId = templateName.Trim().ToLowerInvariant().Replace(' ', '-'),
            TemplateName = templateName,
            SizeBytes = sizeBytes,
            Decision = decision,
        };
        return new FindingRowViewModel(finding, _ => false, (_, _) => { });
    }
}
