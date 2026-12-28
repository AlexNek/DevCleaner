using CommunityToolkit.Mvvm.ComponentModel;
using DevCleaner.Domain;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace DevCleaner.UI.ViewModels;

/// <summary>One clickable entry of the decision legend: the decision label, its finding count and swatch color.</summary>
public sealed record DecisionLegendItem(string Label, int Count, string Swatch)
{
    /// <summary>Formatted finding count shown next to the decision label.</summary>
    public string CountText => Count.ToString("N0");

    /// <summary>Accessible name naming the decision and how many findings are at it.</summary>
    public string AutomationName => $"{Label}: {CountText} {(Count == 1 ? "finding" : "findings")}";
}

/// <summary>
/// Chart overview of the findings currently shown: horizontal bars of the space taken
/// per template and, once the rows carry more than one decision category, a donut of
/// the decision breakdown.
/// </summary>
public sealed class FindingsChartsViewModel : ObservableObject
{
    private static readonly SKColor AccentColor = new(0x0F, 0x6C, 0xBD);
    private static readonly SKColor TextColor = new(0x5C, 0x6B, 0x7A);
    private static readonly SKColor DividerColor = new(0xED, 0xF1, 0xF5);

    private ISeries[] _spaceByTemplateSeries = [];
    private Axis[] _spaceByTemplateXAxes = [];
    private Axis[] _spaceByTemplateYAxes = [];
    private ISeries[] _decisionSeries = [];
    private IReadOnlyList<DecisionLegendItem> _decisionLegend = [];
    private bool _hasFindings;
    private bool _hasDecisionBreakdown;

    public ISeries[] SpaceByTemplateSeries
    {
        get => _spaceByTemplateSeries;
        private set => SetProperty(ref _spaceByTemplateSeries, value);
    }

    public Axis[] SpaceByTemplateXAxes
    {
        get => _spaceByTemplateXAxes;
        private set => SetProperty(ref _spaceByTemplateXAxes, value);
    }

    public Axis[] SpaceByTemplateYAxes
    {
        get => _spaceByTemplateYAxes;
        private set => SetProperty(ref _spaceByTemplateYAxes, value);
    }

    public ISeries[] DecisionSeries
    {
        get => _decisionSeries;
        private set => SetProperty(ref _decisionSeries, value);
    }

    /// <summary>
    /// Clickable legend entries for the decision donut: one per decision present in the shown rows, and
    /// empty while the donut is hidden (fewer than two decision categories, so there is nothing to compare).
    /// </summary>
    public IReadOnlyList<DecisionLegendItem> DecisionLegend
    {
        get => _decisionLegend;
        private set => SetProperty(ref _decisionLegend, value);
    }

    /// <summary>True when at least one finding is in the charted row set.</summary>
    public bool HasFindings
    {
        get => _hasFindings;
        private set => SetProperty(ref _hasFindings, value);
    }

    /// <summary>True when the rows carry more than one decision category, so the donut has something to compare.</summary>
    public bool HasDecisionBreakdown
    {
        get => _hasDecisionBreakdown;
        private set => SetProperty(ref _hasDecisionBreakdown, value);
    }

    /// <summary>Rebuilds both charts from the rows currently shown in the findings table.</summary>
    public void Update(IReadOnlyList<FindingRowViewModel> rows)
    {
        HasFindings = rows.Count > 0;
        BuildSpaceByTemplate(FindingsChartAggregator.SpaceByTemplate(rows));
        var decisions = FindingsChartAggregator.ByDecision(rows);
        HasDecisionBreakdown = decisions.Count > 1;
        BuildDecisions(decisions);
        DecisionLegend = HasDecisionBreakdown
            ? decisions
                .Select(slice => new DecisionLegendItem(slice.Label, slice.Count, ToHex(DecisionColor(slice.Key))))
                .ToArray()
            : [];
    }

    private void BuildSpaceByTemplate(IReadOnlyList<FindingChartSlice> slices)
    {
        SpaceByTemplateSeries =
        [
            new RowSeries<double>
            {
                Values = slices.Select(slice => slice.Value).ToArray(),
                Fill = new SolidColorPaint(AccentColor),
                Stroke = null,
                MaxBarWidth = 18,
                Rx = 3,
                Ry = 3,
                XToolTipLabelFormatter = point => DisplayFormat.Bytes((long)point.Coordinate.PrimaryValue),
            },
        ];
        SpaceByTemplateXAxes =
        [
            new Axis
            {
                MinLimit = 0,
                TextSize = 11,
                LabelsPaint = new SolidColorPaint(TextColor),
                SeparatorsPaint = new SolidColorPaint(DividerColor),
                Labeler = value => DisplayFormat.Bytes((long)value),
            },
        ];
        SpaceByTemplateYAxes =
        [
            new Axis
            {
                Labels = slices.Select(slice => slice.Label).ToArray(),
                IsInverted = true,
                MinStep = 1,
                ForceStepToMin = true,
                TextSize = 11.5,
                LabelsPaint = new SolidColorPaint(TextColor),
                SeparatorsPaint = null,
            },
        ];
    }

    private void BuildDecisions(IReadOnlyList<FindingChartSlice> slices)
    {
        DecisionSeries = slices
            .Select(slice => (ISeries)new PieSeries<int>
            {
                Values = [slice.Count],
                Name = slice.Label,
                Fill = new SolidColorPaint(DecisionColor(slice.Key)),
                // Slices are separate paths, so wherever two slices touch, their antialiased edges blend
                // both decision colors into a thin third-color line. A card-colored separator keeps the
                // edges smooth and clean: neighbouring slices are divided by a thin gap in the card color.
                Stroke = new SolidColorPaint(SKColors.White, 1),
                InnerRadius = 38,
                Pushout = 0,
                HoverPushout = 2,
            })
            .ToArray();
    }

    private static string ToHex(SKColor color)
    {
        return $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}";
    }

    private static SKColor DecisionColor(string decisionKey)
    {
        return Enum.TryParse<CleanupDecision>(decisionKey, out var decision)
            ? decision switch
            {
                CleanupDecision.Exclude => SoftOverWhite(new SKColor(0x8A, 0x5A, 0x00)),
                CleanupDecision.Archive => SoftOverWhite(new SKColor(0x6D, 0x28, 0xD9)),
                CleanupDecision.Recycle => SoftOverWhite(new SKColor(0x10, 0x7C, 0x41)),
                CleanupDecision.DeletePermanently => SoftOverWhite(new SKColor(0xC4, 0x2B, 0x1C)),
                _ => SoftOverWhite(new SKColor(0x47, 0x55, 0x69)),
            }
            : AccentColor;
    }

    /// <summary>
    /// Pre-blends a decision color with the white card at half strength. Pie slices must be painted with
    /// opaque fills: a translucent fill lets the card show through wherever two slices meet and renders
    /// as a third color line.
    /// </summary>
    private static SKColor SoftOverWhite(SKColor color)
    {
        const int Alpha = 0x80;
        return new SKColor(Blend(color.Red), Blend(color.Green), Blend(color.Blue));

        static byte Blend(byte channel) => (byte)((channel * Alpha + 255 * (255 - Alpha)) / 255);
    }
}
