using DevCleaner.Domain;

namespace DevCleaner.UI.Services;

/// <summary>
/// WPF implementation of the application lifetime boundary: shuts down the application on the
/// thread that owns its windows.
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
            application.Shutdown();
            return;
        }

        application.Dispatcher.Invoke(application.Shutdown);
    }
}
