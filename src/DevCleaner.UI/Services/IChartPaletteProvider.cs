namespace DevCleaner.UI.Services;

/// <summary>Supplies the chart color palette so the view model reads theme tokens instead of literals.</summary>
public interface IChartPaletteProvider
{
    ChartPalette GetPalette();
}
