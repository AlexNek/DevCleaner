using DevCleaner.Installer.Services;
using DevCleaner.Installer.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The detection summary driven by the inputs that actually change it (<c>W13</c>): nothing is
/// registered, this bundle is registered, only a related MSI, only a related-bundle registration,
/// and the folder-missing fallback. No case compares versions — the project never calls
/// <c>CompareVersions</c>, so the retired "older/same version" pair returned identical results.
/// </summary>
public sealed class DetectionSummaryFactoryTests
{
    private const string Folder = @"C:\Fake\DevCleaner";
    private const string Default = @"C:\Program Files\DevCleaner";

    private static DetectionFacts Facts(
        bool installed = false,
        string? exeVersion = null,
        bool appPresent = false,
        bool folderExists = true,
        string folder = Folder) =>
        new(folder, installed, exeVersion, appPresent, folderExists, Default);

    [Fact]
    public void Nothing_registered_starts_a_fresh_install()
    {
        var summary = new DetectionSummaryFactory().Build(Facts());

        summary.State.Should().Be(InstallerViewModel.InstallerState.Welcome);
        summary.IsExistingInstall.Should().BeFalse();
        summary.CanRepair.Should().BeFalse();
        summary.CanUninstall.Should().BeFalse();
        summary.InstalledVersion.Should().Be("Unknown");
        summary.MaintenanceNotice.Should().BeEmpty();
        summary.PublishInstallFolder.Should().BeFalse();
    }

    [Fact]
    public void A_registered_bundle_offers_maintenance_with_repair_and_uninstall()
    {
        var summary = new DetectionSummaryFactory().Build(Facts(
            installed: true, exeVersion: "1.2.3", appPresent: true));

        summary.State.Should().Be(InstallerViewModel.InstallerState.Maintenance);
        summary.BundleInstalled.Should().BeTrue();
        summary.CanRepair.Should().BeTrue();
        summary.CanUninstall.Should().BeTrue();
        summary.IsExistingInstall.Should().BeTrue();
        summary.InstalledVersion.Should().Be("1.2.3");
        summary.MaintenanceNotice.Should().BeEmpty();
    }

    [Fact]
    public void A_related_msi_with_the_app_on_disk_is_repairable_through_msiexec()
    {
        var factory = new DetectionSummaryFactory();
        factory.Collect(new RelatedMsiPackageDetected("{msi-product}"));

        var summary = factory.Build(Facts(exeVersion: "2.0.0", appPresent: true));

        summary.RelatedMsiProductCode.Should().Be("{msi-product}");
        summary.BundleInstalled.Should().BeFalse();
        summary.CanRepair.Should().BeTrue();
        summary.CanUninstall.Should().BeTrue();
        summary.State.Should().Be(InstallerViewModel.InstallerState.Maintenance);
        summary.InstalledVersion.Should().Be("2.0.0");
    }

    [Fact]
    public void A_related_msi_without_the_app_on_disk_explains_the_broken_install()
    {
        var factory = new DetectionSummaryFactory();
        factory.Collect(new RelatedMsiPackageDetected("{msi-product}"));

        var summary = factory.Build(Facts());

        summary.MaintenanceNotice.Should().StartWith(
            "DevCleaner is registered on this computer (version Unknown), but its files are missing");
        summary.MaintenanceNotice.Should().EndWith(
            " Use Repair to restore the files, or Uninstall to remove the registration.");
    }

    [Fact]
    public void A_leftover_bundle_registration_is_uninstallable_but_not_repairable()
    {
        var factory = new DetectionSummaryFactory();
        factory.Collect(new RelatedBundleDetected("{bundle-id}", "3.1.4"));

        var summary = factory.Build(Facts());

        summary.RelatedBundleId.Should().Be("{bundle-id}");
        summary.CanRepair.Should().BeFalse();
        summary.CanUninstall.Should().BeTrue();
        summary.IsExistingInstall.Should().BeTrue();
        summary.InstalledVersion.Should().Be("3.1.4");
    }

    [Fact]
    public void A_recorded_folder_that_is_gone_falls_back_to_the_default_and_publishes_it()
    {
        var summary = new DetectionSummaryFactory().Build(Facts(folderExists: false));

        summary.InstallFolder.Should().Be(Default);
        summary.PublishInstallFolder.Should().BeTrue();
    }

    [Fact]
    public void A_recorded_folder_that_is_gone_stays_when_something_can_be_uninstalled()
    {
        var factory = new DetectionSummaryFactory();
        factory.Collect(new RelatedMsiPackageDetected("{msi-product}"));

        var summary = factory.Build(Facts(folderExists: false));

        summary.InstallFolder.Should().Be(Folder);
        summary.PublishInstallFolder.Should().BeFalse();
    }

    [Fact]
    public void The_executable_version_wins_when_burn_reported_nothing_usable()
    {
        var summary = new DetectionSummaryFactory().Build(
            Facts(exeVersion: "4.5.6", appPresent: true));

        summary.InstalledVersion.Should().Be("4.5.6");
    }

    [Fact]
    public void A_pass_commits_its_findings_once_so_a_re_detect_starts_clean()
    {
        var factory = new DetectionSummaryFactory();
        factory.Collect(new RelatedBundleDetected("{bundle-id}", "3.1.4"));
        factory.Build(Facts());

        var second = factory.Build(Facts());

        second.RelatedBundleId.Should().BeNull();
        second.CanUninstall.Should().BeFalse();
        second.State.Should().Be(InstallerViewModel.InstallerState.Welcome);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("Unknown", true)]
    [InlineData("1.2.3", false)]
    public void NeedsExeVersion_marks_the_reports_worth_replacing(string? reported, bool expected) =>
        DetectionSummaryFactory.NeedsExeVersion(reported).Should().Be(expected);
}
