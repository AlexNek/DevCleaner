using DevCleaner.Domain;

namespace DevCleaner.UI.Services;

/// <summary>
/// WPF implementation of the application lifetime boundary: requests shutdown on the thread that
/// owns its windows so an active cleanup stops and records its history before the app exits.
/// </summary>
public sealed class WpfApplicationLifetime : IApplicationLifetime
{
    public void Shutdown()
    {
        var application = System.Windows.Application.Current;
        if (application is null)
        {
            return;
        }

        if (application.Dispatcher.CheckAccess())
        {
            RequestShutdown(application);
            return;
        }

        application.Dispatcher.Invoke(() => RequestShutdown(application));
    }

    private static void RequestShutdown(System.Windows.Application application)
    {
        var mainWindow = application.MainWindow;
        if (mainWindow is { IsLoaded: true })
        {
            // Closing the window runs its close path, which stops an active cleanup after the
            // current item and saves its history before the main window closes the application.
            mainWindow.Close();
            return;
        }

        application.Shutdown();
    }
}
