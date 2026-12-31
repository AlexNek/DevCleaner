using System.Linq;
using System.Reflection;
using System.Windows.Media;
using System.Xml.Linq;
using DevCleaner.UI.Services;
using FluentAssertions;
using SkiaSharp;
using Xunit;

namespace DevCleaner.UI.Test;

/// <summary>
/// Theme chart palette drift guard (refactor 02, D8): reads the theme's brush tokens from the embedded
/// resource — no running <c>Application</c>, no STA thread — and asserts the provider returns today's
/// colours and that the blended decision fills equal today's literals. A mistyped, renamed or dropped
/// token fails the presence check; a mis-wired provider key or changed value fails the palette equality.
/// </summary>
public sealed class ChartPaletteDriftTests
{
    private static readonly (string Key, byte R, byte G, byte B)[] Tokens =
    [
        ("DcAccentBrush", 0x0F, 0x6C, 0xBD),
        ("DcTextSecondaryBrush", 0x5C, 0x6B, 0x7A),
        ("DcDividerBrush", 0xED, 0xF1, 0xF5),
        ("DcSurfaceBrush", 0xFF, 0xFF, 0xFF),
        ("DcNeutralBrush", 0x47, 0x55, 0x69),
        ("DcSuccessBrush", 0x10, 0x7C, 0x41),
        ("DcWarningBrush", 0x8A, 0x5A, 0x00),
        ("DcDangerBrush", 0xC4, 0x2B, 0x1C),
        ("DcArchiveBrush", 0x6D, 0x28, 0xD9),
    ];

    [Fact]
    public void Every_theme_token_the_provider_reads_is_present_with_todays_value()
    {
        var brushes = ReadThemeBrushes();
        foreach (var (key, r, g, b) in Tokens)
        {
            brushes.Should().ContainKey(key, $"the provider reads {key} from the theme");
            Parse(brushes[key]).Should().Be(Color.FromRgb(r, g, b), $"{key} drifted from its documented colour");
        }
    }

    [Fact]
    public void Provider_over_the_theme_returns_exactly_todays_palette()
    {
        var palette = new ThemeChartPaletteProvider(Lookup()).GetPalette();
        palette.Should().Be(ChartPalette.Light);
    }

    [Fact]
    public void Blended_decision_fills_over_the_theme_surface_equal_todays_literals()
    {
        var palette = new ThemeChartPaletteProvider(Lookup()).GetPalette();
        palette.DecisionColor("Keep").Should().Be(new SKColor(162, 169, 179));
        palette.DecisionColor("Exclude").Should().Be(new SKColor(196, 172, 127));
        palette.DecisionColor("Archive").Should().Be(new SKColor(181, 147, 235));
        palette.DecisionColor("Recycle").Should().Be(new SKColor(135, 189, 159));
        palette.DecisionColor("DeletePermanently").Should().Be(new SKColor(225, 148, 141));
        palette.DecisionColor("not-a-decision").Should().Be(new SKColor(0x0F, 0x6C, 0xBD));
    }

    private static Func<string, Color?> Lookup()
    {
        var brushes = ReadThemeBrushes();
        // Fail on an unknown key instead of returning null: a null lets the provider's Light
        // fallback silently mask a typo in the keys ThemeChartPaletteProvider asks for.
        return key => brushes.TryGetValue(key, out var hex)
            ? Parse(hex)
            : throw new InvalidOperationException(
                $"the provider requested '{key}', which the theme does not define — the drift test's token list is out of sync");
    }

    private static Dictionary<string, string> ReadThemeBrushes()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DevCleanerTheme.xaml");
        stream.Should().NotBeNull("the theme is embedded so the palette can be checked without a running application");
        var xaml = XDocument.Load(stream!);
        var xns = XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml");
        return xaml.Descendants()
            .Where(e => e.Name.LocalName == "SolidColorBrush" && e.Attribute(xns + "Key") is { } key)
            .ToDictionary(
                e => e.Attribute(xns + "Key")!.Value,
                e => e.Attribute("Color")!.Value);
    }

    private static Color Parse(string hex)
    {
        hex = hex.TrimStart('#');
        return Color.FromRgb(
            Convert.ToByte(hex.Substring(0, 2), 16),
            Convert.ToByte(hex.Substring(2, 2), 16),
            Convert.ToByte(hex.Substring(4, 2), 16));
    }
}
