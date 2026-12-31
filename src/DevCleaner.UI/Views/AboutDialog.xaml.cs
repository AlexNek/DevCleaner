using System.Windows;
using DevCleaner.UI.ViewModels;

namespace DevCleaner.UI.Views;

public partial class AboutDialog : Window
{
    private readonly AboutDialogViewModel _viewModel;

    public AboutDialog(AboutDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
    }

    private void OnCloseRequested() => Close();

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CloseRequested -= OnCloseRequested;
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
