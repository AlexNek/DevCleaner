using System.Windows.Media;
using SkiaSharp;

namespace DevCleaner.UI.Services;

/// <summary>
/// Builds the chart palette from the theme brush tokens through an injected lookup, so the nine
/// resource keys live in one place and are drivable from a test. A missed lookup falls back to
/// <see cref="ChartPalette.Light"/>.
/// </summary>
public sealed class ThemeChartPaletteProvider(Func<string, Color?> lookup) : IChartPaletteProvider
{
    public ChartPalette GetPalette() => new(
        Accent: Resolve("DcAccentBrush", ChartPalette.Light.Accent),
        Text: Resolve("DcTextSecondaryBrush", ChartPalette.Light.Text),
        Divider: Resolve("DcDividerBrush", ChartPalette.Light.Divider),
        Surface: Resolve("DcSurfaceBrush", ChartPalette.Light.Surface),
        Neutral: Resolve("DcNeutralBrush", ChartPalette.Light.Neutral),
        Success: Resolve("DcSuccessBrush", ChartPalette.Light.Success),
        Warning: Resolve("DcWarningBrush", ChartPalette.Light.Warning),
        Danger: Resolve("DcDangerBrush", ChartPalette.Light.Danger),
        Archive: Resolve("DcArchiveBrush", ChartPalette.Light.Archive));

    private SKColor Resolve(string key, SKColor fallback)
        => lookup(key) is { } color ? new SKColor(color.R, color.G, color.B) : fallback;

    /// <summary>Production lookup over the running application's resources; returns null when unavailable.</summary>
    public static ThemeChartPaletteProvider FromApplicationResources()
        => new(key => System.Windows.Application.Current?.Resources[key] is SolidColorBrush brush
            ? brush.Color
            : (Color?)null);
}
