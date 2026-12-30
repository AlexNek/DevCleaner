using AutoUpdaterDotNET;

namespace DevCleaner.Infrastructure;

/// <summary>
/// The only type that names the <c>AutoUpdater</c> static class: it subscribes to the SDK's static
/// events once for its lifetime, sets the SDK's static options for a check, and re-raises both
/// callbacks as instance events carrying the SDK's own argument instance.
/// </summary>
internal sealed class AutoUpdaterGateway : IAutoUpdaterGateway
{
    /// <summary>User agent the feed request carries, so a release API sees the app and not a generic client.</summary>
    private const string HttpUserAgent = "DevCleaner-AutoUpdater";

    public AutoUpdaterGateway()
    {
        // Subscribe once for the gateway lifetime. AutoUpdater.Start() runs the check on a
        // background thread, so unsubscribing right after Start() would drop the handler before
        // the feed is parsed (falling back to the default XML parser which cannot handle GitHub's
        // JSON release feeds).
        AutoUpdater.ParseUpdateInfoEvent += OnParseUpdateInfo;

        // Handle the result ourselves instead of letting AutoUpdater.NET show its built-in modal
        // dialog — we surface a non-blocking banner instead.
        AutoUpdater.CheckForUpdateEvent += OnCheckForUpdate;
    }

    public event Action<ParseUpdateInfoEventArgs>? ParseUpdateInfo;

    public event Action<UpdateInfoEventArgs>? CheckForUpdate;

    public void Start(string feedUrl, bool reportErrors, Version installedVersion)
    {
        AutoUpdater.InstalledVersion = installedVersion;
        AutoUpdater.HttpUserAgent = HttpUserAgent;
        AutoUpdater.ReportErrors = reportErrors;
        AutoUpdater.ShowSkipButton = false;
        AutoUpdater.ShowRemindLaterButton = false;
        AutoUpdater.RunUpdateAsAdmin = false;

        AutoUpdater.Start(feedUrl);
    }

    private void OnParseUpdateInfo(ParseUpdateInfoEventArgs args) => ParseUpdateInfo?.Invoke(args);

    private void OnCheckForUpdate(UpdateInfoEventArgs args) => CheckForUpdate?.Invoke(args);
}
