using AutoUpdaterDotNET;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Seam over the <c>AutoUpdater</c> static facade: it starts a feed check and surfaces the two SDK
/// callbacks as instance events, so the update flow can be driven and tested without static state.
/// </summary>
/// <remarks>
/// The events are raised synchronously and carry the SDK's own argument instance: the coordinator
/// writes <see cref="ParseUpdateInfoEventArgs.UpdateInfo"/> for the library to read back after the
/// parse event returns, and pairs an installer digest to the exact update object by reference. A
/// rewrapped or deferred argument would silently drop a stated digest.
/// </remarks>
internal interface IAutoUpdaterGateway
{
    /// <summary>Raised when the library hands the fetched feed text over for parsing.</summary>
    event Action<ParseUpdateInfoEventArgs>? ParseUpdateInfo;

    /// <summary>Raised when the check completes, with the update info or the failure.</summary>
    event Action<UpdateInfoEventArgs>? CheckForUpdate;

    /// <summary>
    /// Sets the SDK's static options for one check and starts it. The check itself runs on a
    /// background thread and reports through the two events above.
    /// </summary>
    void Start(string feedUrl, bool reportErrors, Version installedVersion);
}
