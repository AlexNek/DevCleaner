using System.ComponentModel;
using System.Windows.Controls;
using DevCleaner.UI.Services;
using DevCleaner.UI.ViewModels;
using Wpf.Ui.Controls;

namespace DevCleaner.UI.Views;

public partial class MainWindow : FluentWindow
{
    private System.Windows.Controls.DataGrid? _findingsGrid;

    /// <summary>True while the close sequence is stopping a cleanup run and flushing the queued session writes.</summary>
    private bool _isFinishingClose;

    /// <summary>
    /// True once that sequence has been started. Gives the close the sequence re-issues a way through the handler,
    /// and makes sure a second close never repeats the wait — the queue's own disposal flush is what covers an exit
    /// that bypasses this one (refactors/05 D2).
    /// </summary>
    private bool _closeSequenceStarted;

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

        if (_isFinishingClose)
        {
            // A repeat request (a second Alt+F4, the taskbar's Close) arrives while the stop or the flush is still
            // running. Cancelling here is what keeps the window from going away mid-flush; the sequence below is the
            // one that closes it.
            e.Cancel = true;
            return;
        }

        if (_closeSequenceStarted)
        {
            // The close this handler re-issued once the sequence finished: there is nothing left to wait for, and
            // falling through without cancelling lets the window go.
            return;
        }

        // Cancelled before the first await, so the window is still here when the flush completes. Awaiting it
        // without cancelling let WPF destroy the window while the queued session writes were still running, and the
        // flush was best effort at best.
        e.Cancel = true;
        _isFinishingClose = true;
        _closeSequenceStarted = true;
        viewModel.BeginClosing();
        try
        {
            // Settle a pending or active cleanup first — also one whose profile save is still held — so the
            // history and session writes it makes on winding down are covered by the flush below, and BeginClosing
            // above keeps any new run out while the sequence waits.
            await viewModel.StopCleanupForCloseAsync();
            // The profile and settings writes a command left running have to reach the store before the window
            // goes, or the change is lost with no queue left to retry it; the session flush below is bounded the
            // same way and covers the discovery snapshots.
            await viewModel.WaitPendingPersistenceForCloseAsync();
            await viewModel.FlushSessionSaveForCloseAsync();
        }
        finally
        {
            _isFinishingClose = false;
            // Deferred through the dispatcher so the close runs after this Closing event has returned. Awaiting a
            // task that was already complete resumes this handler synchronously, and calling Close() here re-entered
            // the Closing event from inside itself — the idle window with an empty queue never went away.
            _ = Dispatcher.BeginInvoke(new Action(Close), System.Windows.Threading.DispatcherPriority.Background);
        }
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
