using System.Diagnostics;
using System.IO;
using System.Net.Http;

using AutoUpdaterDotNET;

using DevCleaner.Domain;

using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Provides application auto-update via a configured release feed (GitHub Releases JSON or
/// AutoUpdater.NET XML) using AutoUpdater.NET, with self-downloaded and SHA-256 verified installers.
/// </summary>
/// <remarks>
/// Coordinator: it owns the single-flight install guard, the update the last check selected and the
/// pairing of a digest to exactly that update, and joins the feed parser, the package downloader and
/// the installer launcher. The feed itself is reached through <see cref="IAutoUpdaterGateway"/>.
/// </remarks>
public sealed class UpdateService : IUpdateService
{
    private readonly ILogger<UpdateService> _logger;
    private readonly IAutoUpdaterGateway _gateway;
    private readonly UpdateFeedParser _parser;
    private readonly UpdatePackageDownloader _downloader;
    private readonly UpdateInstallerLauncher _launcher;
    private readonly string _updateUrl;

    private PendingInstall? _pendingInstall;

    /// <summary>
    /// The update info object produced by the last parse together with the digest that same feed
    /// stated for its installer. Paired by reference rather than kept in a shared digest field, so
    /// a check started between a parse and its completion can neither clear nor replace the pair
    /// belonging to the update that check is completing.
    /// </summary>
    private ParsedFeed? _parsedFeed;

    private bool _reportErrors;
    private int _installInProgress;

    /// <summary>
    /// The update selected by the last completed check together with the SHA-256 its
    /// feed stated for the installer, or null when the release publishes only a
    /// `.sha256` file beside it. Held as one value so a later check cannot pair one
    /// update's URL with another feed's digest.
    /// </summary>
    private sealed record PendingInstall(UpdateInfoEventArgs Args, string? ExpectedSha256);

    public UpdateService(ILogger<UpdateService> logger, string updateUrl, IApplicationLifetime lifetime)
        : this(logger, updateUrl, lifetime, new AutoUpdaterGateway())
    {
    }

    /// <summary>
    /// Composition seam: the gateway is the only dependency that reaches the updater library's
    /// static facade, so a test can drive a check without the library running.
    /// </summary>
    internal UpdateService(
        ILogger<UpdateService> logger,
        string updateUrl,
        IApplicationLifetime lifetime,
        IAutoUpdaterGateway gateway)
    {
        _logger = logger;
        _gateway = gateway;
        _updateUrl = updateUrl?.Trim() ?? string.Empty;
        _parser = new UpdateFeedParser(logger);
        _downloader = new UpdatePackageDownloader(ReportInstallProgress);
        _launcher = new UpdateInstallerLauncher(logger, lifetime, ReportInstallProgress);

        // Subscribed for the service lifetime: the check runs on a background thread, so the
        // handlers must outlive the Start call for the feed to reach our parser at all.
        _gateway.ParseUpdateInfo += OnParseUpdateInfo;
        _gateway.CheckForUpdate += OnCheckForUpdate;
    }

    public UpdateCheckResult? LastCheck { get; private set; }

    public event EventHandler<UpdateCheckCompletedEventArgs>? UpdateCheckCompleted;

    public event EventHandler<InstallProgressEventArgs>? InstallProgressChanged;

    public void CheckForUpdates(bool reportErrors = false)
    {
        _logger.LogInformation(
            "Checking for updates (reportErrors={ReportErrors}, url={Url})",
            reportErrors,
            _updateUrl);

        _reportErrors = reportErrors;

        if (string.IsNullOrWhiteSpace(_updateUrl))
        {
            // The release feed URL is configured in appsettings.json (Update:Url) and may not be
            // published yet; say so instead of letting the updater try a relative address.
            _logger.LogInformation("No update feed URL is configured; update check skipped");
            LastCheck = new UpdateCheckResult(false, null, null, null)
            {
                ErrorMessage = "No update feed URL is configured."
            };
            UpdateCheckCompleted?.Invoke(
                this,
                new UpdateCheckCompletedEventArgs(LastCheck, reportErrors, isError: true));
            return;
        }

        // Read outside the guard, as at baseline: an argument to the start call, not guarded work.
        var installedVersion = UpdateFeedParser.GetInstalledVersion();

        try
        {
            _gateway.Start(_updateUrl, reportErrors, installedVersion);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Update check failed");
            // The updater never reached the feed, so no callback will report it: the check has to end in the same
            // error result the empty-URL branch produces, or a manual check stays on "Checking for updates…".
            // ex.Message keeps the convention the feed-error branch (OnCheckForUpdate) already uses.
            LastCheck = new UpdateCheckResult(false, null, null, null)
            {
                ErrorMessage = ex.Message
            };
            UpdateCheckCompleted?.Invoke(
                this,
                new UpdateCheckCompletedEventArgs(LastCheck, reportErrors, isError: true));
        }
    }

    public void InstallUpdate()
    {
        var pending = _pendingInstall;
        if (pending is null)
        {
            _logger.LogWarning("InstallUpdate called but no update is available");
            return;
        }

        // Capture the update and its digest now so the background task uses the pair
        // selected by this check, not a later OnCheckForUpdate reassignment.
        _ = InstallUpdate(() => InstallUpdateAsync(pending));
    }

    /// <summary>
    /// Runs one install attempt, rejecting a second call while an attempt is still running so a
    /// double-click cannot start two installers.
    /// </summary>
    internal Task InstallUpdate(Func<Task> operation)
    {
        if (Interlocked.CompareExchange(ref _installInProgress, 1, 0) != 0)
        {
            _logger.LogInformation("InstallUpdate ignored because an update attempt is already running");
            return Task.CompletedTask;
        }

        try
        {
            InstallProgressChanged?.Invoke(
                this,
                new InstallProgressEventArgs(InstallProgressState.Downloading));

            // Run on a thread-pool thread so the UI thread stays responsive.
            return Task.Run(async () =>
            {
                try
                {
                    await operation().ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Exchange(ref _installInProgress, 0);
                }
            });
        }
        catch
        {
            Interlocked.Exchange(ref _installInProgress, 0);
            throw;
        }
    }

    /// <summary>
    /// Downloads and verifies the pending installer, then launches it. A failure is reported through
    /// the progress event with the phase the flow had reached, so the message names the real cause.
    /// </summary>
    private async Task InstallUpdateAsync(PendingInstall pending)
    {
        UpdateInstallerTarget? target = null;
        var phase = EUpdatePhase.SavingInstaller;
        try
        {
            target = UpdateInstallerTarget.Create(Path.GetTempPath(), pending.Args.CurrentVersion);
            // Download ourselves instead of AutoUpdater.DownloadUpdate, which
            // launches .exe installers without arguments (interactive setup).
            var installerPath = await _downloader.DownloadInstallerAsync(
                pending.Args.DownloadURL,
                target,
                pending.ExpectedSha256).ConfigureAwait(false);

            phase = EUpdatePhase.LaunchingInstaller;
            await LaunchInstallerAsync(
                installerPath,
                startInfo => Process.Start(startInfo),
                _launcher.ShutdownApplicationAsync).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Update install failed");

            var userMessage = UpdateFailureDescription.Describe(ex, target?.Folder, phase);

            InstallProgressChanged?.Invoke(
                this,
                new InstallProgressEventArgs(InstallProgressState.Failed, userMessage));
        }
    }

    /// <summary>
    /// Forwards to the package downloader. Kept so callers drive the download through the service
    /// they already hold rather than through a second collaborator.
    /// </summary>
    internal Task<string> DownloadInstallerAsync(
        string url, UpdateInstallerTarget target, HttpClient http, string? expectedSha256) =>
        _downloader.DownloadInstallerAsync(url, target, http, expectedSha256);

    /// <summary>Forwards to the installer launcher, which owns the silent switches and the shutdown.</summary>
    internal Task LaunchInstallerAsync(
        string installerPath, Action<ProcessStartInfo> launch, Func<Task> shutdown) =>
        _launcher.LaunchInstallerAsync(installerPath, launch, shutdown);

    /// <summary>
    /// Raises <see cref="InstallProgressChanged"/> with this service as sender. The collaborators
    /// report through it, so progress reaches the UI through the interface event from one place and
    /// in the order the flow produced it.
    /// </summary>
    private void ReportInstallProgress(InstallProgressEventArgs args) =>
        InstallProgressChanged?.Invoke(this, args);

    private void OnCheckForUpdate(UpdateInfoEventArgs args)
    {
        if (args.Error is not null)
        {
            _logger.LogWarning(args.Error, "Update check failed");
            LastCheck = new UpdateCheckResult(false, null, null, null)
                            {
                                ErrorMessage = args.Error.Message
                            };
            UpdateCheckCompleted?.Invoke(
                this,
                new UpdateCheckCompletedEventArgs(LastCheck, _reportErrors, isError: true));
            return;
        }

        if (args.IsUpdateAvailable)
        {
            _pendingInstall = new PendingInstall(args, DigestStatedByFeed(args));
            var version = Version.TryParse(args.CurrentVersion, out var v) ? v : null;
            LastCheck = new UpdateCheckResult(true, version, args.DownloadURL, args.ChangelogURL);
        }
        else
        {
            _pendingInstall = null;
            LastCheck = new UpdateCheckResult(false, null, null, null);
        }

        _logger.LogInformation(
            "Update check completed. Update available: {Available}",
            LastCheck.IsUpdateAvailable);

        UpdateCheckCompleted?.Invoke(
            this,
            new UpdateCheckCompletedEventArgs(LastCheck, _reportErrors));
    }

    /// <summary>
    /// The installer digest the feed that produced <paramref name="args"/> stated for it, or null
    /// when that feed stated none or the captured pair belongs to a different update.
    /// </summary>
    private string? DigestStatedByFeed(UpdateInfoEventArgs args) =>
        _parsedFeed is { } parsed && ReferenceEquals(parsed.Info, args) ? parsed.Sha256 : null;

    private void OnParseUpdateInfo(ParseUpdateInfoEventArgs args)
    {
        try
        {
            var parsed = _parser.Parse(args.RemoteData);
            if (parsed is null)
                return;

            // The digest is captured with the update it belongs to, before the completion callback
            // runs, so no later check can clear or replace it.
            _parsedFeed = parsed;
            args.UpdateInfo = parsed.Info;

            _logger.LogInformation(
                "Update info parsed ({FeedFormat}): version={Version}, url={Url}",
                parsed.FeedFormat,
                parsed.Info.CurrentVersion,
                parsed.Info.DownloadURL);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse update feed");
        }
    }
}
