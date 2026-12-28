namespace DevCleaner.Domain;

/// <summary>
/// Lets an installed update close the running application so the installer can replace its files.
/// </summary>
public interface IApplicationLifetime
{
    /// <summary>Requests application shutdown; safe to call from any thread.</summary>
    void Shutdown();
}
