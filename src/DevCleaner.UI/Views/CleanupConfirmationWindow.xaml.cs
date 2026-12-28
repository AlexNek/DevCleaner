using System.Windows;
using DevCleaner.UI.Services;
using DevCleaner.UI.ViewModels;

namespace DevCleaner.UI.Views;

public partial class CleanupConfirmationWindow : Window
{
    public CleanupConfirmationWindow()
    {
        InitializeComponent();
    }

    /// <summary>Outcome of the confirmation; not confirmed unless the user clicks confirm.</summary>
    public CleanupConfirmationResult Result { get; private set; } = new(false, false);

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        var acknowledged = DataContext is CleanupConfirmationViewModel viewModel && viewModel.PermanentAcknowledged;
        Result = new CleanupConfirmationResult(true, acknowledged);
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Result = new CleanupConfirmationResult(false, false);
        DialogResult = false;
    }
}
