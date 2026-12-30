using DevCleaner.Installer.Services;
using static DevCleaner.Installer.ViewModels.InstallerViewModel;

namespace DevCleaner.Installer.ViewModels;

/// <summary>What a detection pass found, gathered by the view model through its seams.</summary>
public sealed record DetectionFacts(
    string InstallFolder,
    bool BundleInstalled,
    string? ExeVersion,
    bool IsApplicationPresent,
    bool RecordedFolderExists,
    string DefaultInstallFolder);

/// <summary>
/// The committed result of one detection pass: the maintenance-page conditions, the
/// folder to install into and the page to show.
/// </summary>
public sealed record DetectionSummary(
    bool BundleInstalled,
    string? RelatedBundleId,
    string? RelatedMsiProductCode,
    bool IsExistingInstall,
    bool IsAppPresent,
    bool CanRepair,
    bool CanUninstall,
    string InstalledVersion,
    string MaintenanceNotice,
    string InstallFolder,
    bool PublishInstallFolder,
    InstallerState State);

/// <summary>
/// Collects the related-item findings of the running detection pass and turns them,
/// with the machine facts the view model read through its seams, into the
/// maintenance/welcome state. Values in, values out - no WPF, no Burn, no filesystem.
/// </summary>
public sealed class DetectionSummaryFactory
{
    private bool _relatedBundleSeen;
    private string? _bundleVersion;
    private string? _relatedBundleId;
    private string? _relatedMsiProductCode;

    /// <summary>
    /// A related bundle registration was detected (identity + reported version).
    /// Collected only; <see cref="Build"/> resets and commits, so an uninstall that
    /// removed the registration is reflected on the next detect.
    /// </summary>
    public void Collect(RelatedBundleDetected detected)
    {
        _relatedBundleSeen = true;
        _bundleVersion = detected.Version;
        _relatedBundleId = detected.BundleId;
    }

    /// <summary>
    /// A related MSI product sharing the upgrade code was detected (e.g. an orphan MSI
    /// installed directly). Collected; <see cref="Build"/> commits it.
    /// </summary>
    public void Collect(RelatedMsiPackageDetected detected)
    {
        if (!string.IsNullOrEmpty(detected.ProductCode))
            _relatedMsiProductCode = detected.ProductCode;
    }

    public DetectionSummary Build(DetectionFacts facts)
    {
        var pass = Commit();

        // Repair can restore files when this bundle itself is registered
        // (Burn maintains it) or a related MSI product was detected
        // (maintained through msiexec). Uninstall additionally works for
        // a leftover related-bundle registration via its ARP quiet uninstaller.
        var canRepair = facts.BundleInstalled || !string.IsNullOrEmpty(pass.RelatedMsiProductCode);
        var canUninstall = canRepair || !string.IsNullOrEmpty(pass.RelatedBundleId);
        var version = ResolveVersion(facts, pass.Version);
        var (installFolder, publish) = ResolveFolder(facts, canUninstall);

        // Registration without files on disk (folder deleted manually or a partial
        // uninstall) still counts as an existing install, and the maintenance page
        // explains what is available instead of pretending the app is present.
        var isExisting = facts.IsApplicationPresent || canUninstall || pass.HadRelatedBundle;
        var notice = isExisting && !facts.IsApplicationPresent
            ? MaintenanceMessages.MaintenanceNotice(version, canRepair, canUninstall)
            : string.Empty;

        return new DetectionSummary(
            facts.BundleInstalled,
            pass.RelatedBundleId,
            pass.RelatedMsiProductCode,
            isExisting,
            facts.IsApplicationPresent,
            canRepair,
            canUninstall,
            version,
            notice,
            installFolder,
            publish,
            isExisting ? InstallerState.Maintenance : InstallerState.Welcome);
    }

    /// <summary>What one detection pass collected, committed and cleared in a single step.</summary>
    private sealed record Pass(string? RelatedBundleId, string? RelatedMsiProductCode, bool HadRelatedBundle, string Version);

    /// <summary>
    /// Commits this pass and clears the collected findings: a re-detect after
    /// uninstall/repair must reflect the current machine state, not keep stale
    /// "already installed" flags.
    /// </summary>
    private Pass Commit()
    {
        var committed = new Pass(_relatedBundleId, _relatedMsiProductCode, _relatedBundleSeen, _bundleVersion ?? string.Empty);
        _relatedBundleSeen = false;
        _bundleVersion = null;
        _relatedBundleId = null;
        _relatedMsiProductCode = null;
        return committed;
    }

    /// <summary>
    /// Ground truth wins over what Burn reported: take the version from the exe
    /// metadata when detection only reported "Unknown" (orphan MSI) or found nothing.
    /// </summary>
    private static string ResolveVersion(DetectionFacts facts, string reported) =>
        facts.IsApplicationPresent && NeedsExeVersion(reported) && facts.ExeVersion is not null
            ? facts.ExeVersion
            : reported is "" or "Unknown" ? "Unknown" : reported;

    /// <summary>
    /// The recorded path can point InstallFolder at a folder that no longer exists
    /// (moved or deleted outside Setup). Without anything registered that path is
    /// meaningless - fall back to the default location, and publish it so the engine,
    /// and through it the MSI, installs there too.
    /// </summary>
    private static (string Folder, bool Publish) ResolveFolder(DetectionFacts facts, bool canUninstall) =>
        !facts.IsApplicationPresent && !canUninstall && !facts.RecordedFolderExists
            ? (facts.DefaultInstallFolder, true)
            : (facts.InstallFolder, false);

    /// <summary>True when Burn reported no usable version and the exe metadata has to be read.</summary>
    public static bool NeedsExeVersion(string? detectedVersion) =>
        string.IsNullOrEmpty(detectedVersion) || detectedVersion == "Unknown";
}
