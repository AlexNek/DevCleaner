namespace DevCleaner.Infrastructure;

/// <summary>
/// The phase of an update install in which a failure occurred.
/// </summary>
internal enum EUpdatePhase
{
    SavingInstaller,

    LaunchingInstaller
}
