using System.Windows;
using DevCleaner.UI.ViewModels;

namespace DevCleaner.UI.Views;

public partial class InvestigationWindow : Window
{
    private InvestigationViewModel? _viewModel;

    public InvestigationWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is InvestigationViewModel viewModel)
        {
            _viewModel = viewModel;
            viewModel.RequestClose += Close;
            await viewModel.InitializeAsync();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.RequestClose -= Close;
            _viewModel = null;
        }
    }
}
