using System.ComponentModel;
using System.Windows.Controls;
using DevCleaner.UI.Services;
using DevCleaner.UI.ViewModels;
using Wpf.Ui.Controls;

namespace DevCleaner.UI.Views;

public partial class MainWindow : FluentWindow
{
    private System.Windows.Controls.DataGrid? _findingsGrid;
    private bool _isStoppingCleanupForClose;
    private bool _sessionSaveFlushed;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Title = AppInfo.FullTitle;
        viewModel.Findings.SelectAllShownRequested += OnSelectAllShownRequested;
        ContentRendered += OnContentRendered;
        Closing += OnClosing;
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (_isStoppingCleanupForClose || !viewModel.IsCleaning)
        {
            e.Cancel = _isStoppingCleanupForClose;
            if (!e.Cancel)
            {
                await FlushSessionSaveAsync(viewModel);
            }

            return;
        }

        e.Cancel = true;
        _isStoppingCleanupForClose = true;
        try
        {
            await viewModel.StopCleanupForCloseAsync();
        }
        finally
        {
            _isStoppingCleanupForClose = false;
            await FlushSessionSaveAsync(viewModel);
            Close();
        }
    }

    /// <summary>
    /// Gives the queued session writes one chance to reach the store on the path that closes the window; the queue's
    /// own disposal flush covers the exits that bypass this one (refactors/05 D2). Once per close sequence.
    /// </summary>
    private async Task FlushSessionSaveAsync(MainViewModel viewModel)
    {
        if (_sessionSaveFlushed)
        {
            return;
        }

        _sessionSaveFlushed = true;
        await viewModel.FlushSessionSaveAsync();
    }

    private async void OnContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnContentRendered;
        if (DataContext is MainViewModel viewModel)
        {
            await viewModel.InitializeAsync();
        }
    }

    private void OnFindingsGridLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        _findingsGrid = sender as System.Windows.Controls.DataGrid;
    }

    private void OnFindingsGridUnloaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (ReferenceEquals(_findingsGrid, sender))
        {
            _findingsGrid = null;
        }
    }

    private void OnSelectAllShownRequested()
    {
        _findingsGrid?.SelectAll();
    }

    private void OnFindingsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && sender is System.Windows.Controls.DataGrid grid)
        {
            viewModel.Findings.SetSelection(grid.SelectedItems.OfType<FindingRowViewModel>());
        }
    }
}
