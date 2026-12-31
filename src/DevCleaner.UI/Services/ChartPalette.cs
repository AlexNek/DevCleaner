using DevCleaner.Domain;
using SkiaSharp;

namespace DevCleaner.UI.Services;

/// <summary>
/// The chart color set, sourced from the theme tokens by <see cref="ThemeChartPaletteProvider"/>.
/// Holds the decision-to-color mapping and the slice blend so no view model names a color literal.
/// </summary>
public sealed record ChartPalette(
    SKColor Accent,
    SKColor Text,
    SKColor Divider,
    SKColor Surface,
    SKColor Neutral,
    SKColor Success,
    SKColor Warning,
    SKColor Danger,
    SKColor Archive)
{
    /// <summary>Fallback palette carrying the values the current theme defines, used when a token lookup misses.</summary>
    public static ChartPalette Light { get; } = new(
        Accent: new SKColor(0x0F, 0x6C, 0xBD),
        Text: new SKColor(0x5C, 0x6B, 0x7A),
        Divider: new SKColor(0xED, 0xF1, 0xF5),
        Surface: new SKColor(0xFF, 0xFF, 0xFF),
        Neutral: new SKColor(0x47, 0x55, 0x69),
        Success: new SKColor(0x10, 0x7C, 0x41),
        Warning: new SKColor(0x8A, 0x5A, 0x00),
        Danger: new SKColor(0xC4, 0x2B, 0x1C),
        Archive: new SKColor(0x6D, 0x28, 0xD9));

    /// <summary>The donut fill for one decision key; an unknown key falls back to the accent.</summary>
    public SKColor DecisionColor(string decisionKey)
        => Enum.TryParse<CleanupDecision>(decisionKey, out var decision)
            ? decision switch
            {
                CleanupDecision.Exclude => SoftOver(Warning),
                CleanupDecision.Archive => SoftOver(Archive),
                CleanupDecision.Recycle => SoftOver(Success),
                CleanupDecision.DeletePermanently => SoftOver(Danger),
                _ => SoftOver(Neutral),
            }
            : Accent;

    /// <summary>
    /// Pre-blends a decision color with the card surface at half strength. Pie slices need opaque fills:
    /// a translucent fill lets the surface show through where two slices meet and renders as a third-color line.
    /// </summary>
    public SKColor SoftOver(SKColor color)
    {
        const int Alpha = 0x80;
        return new SKColor(
            Blend(color.Red, Surface.Red),
            Blend(color.Green, Surface.Green),
            Blend(color.Blue, Surface.Blue));

        static byte Blend(byte channel, byte background) =>
            (byte)((channel * Alpha + background * (255 - Alpha)) / 255);
    }
}
