using DevCleaner.Installer.Services;
using DevCleaner.Installer.ViewModels;
using FluentAssertions;
using Xunit;
using State = DevCleaner.Installer.ViewModels.InstallerViewModel.InstallerState;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The maintenance routes that go through Burn or msiexec (<c>E6</c>, <c>E7</c>, <c>E8</c>,
/// <c>W23</c>): which route the detected machine picks, and how the leftover-cleanup gate decides
/// the line the re-detect then reports.
/// </summary>
public sealed class MaintenanceRouteTests
{
    private const string Folder = @"C:\Fake\DevCleaner";
    private const string Exe = Folder + "\\DevCleaner.exe";
    private const string Removed = "DevCleaner was removed from this computer.";
    private const string Remains = "The DevCleaner registration was removed, but some files remain.";

    private readonly FakeGateway _gateway = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeMaintenance _maintenance = new();
    private readonly FakeCleanup _cleanup = new();
    private readonly FakeLocation _location = new();
    private readonly InstallerViewModel _vm;

    public MaintenanceRouteTests() =>
        _vm = new InstallerViewModel(
            _gateway, _dialogs, _maintenance, _cleanup, new FakeLauncher(), _location);

    [Fact]
    public async Task The_registered_bundle_is_repaired_by_burn()
    {
        DetectRegisteredBundle();

        await _vm.RepairCommand.ExecuteAsync(null);

        _gateway.Planned.Should().Equal(InstallerAction.Repair);
        _maintenance.MsiExecRuns.Should().BeEmpty();
    }

    [Fact]
    public async Task An_orphan_msi_is_repaired_through_msiexec_and_the_line_waits_for_the_re_detect()
    {
        DetectOrphanMsi();

        await _vm.RepairCommand.ExecuteAsync(null);

        _maintenance.MsiExecRuns.Should().Equal("/f{msi-product}");
        _gateway.DetectCalls.Should().Be(1);
        _vm.StatusMessage.Should().BeEmpty();

        ReDetect().Should().Be("Repair completed successfully.");
    }

    [Fact]
    public async Task A_repair_msiexec_refused_leaves_a_warning_and_no_result_line()
    {
        DetectOrphanMsi();
        _maintenance.MsiExecExitCode = 1603;

        await _vm.RepairCommand.ExecuteAsync(null);

        _dialogs.Warnings.Should().Equal("Repair did not complete (msiexec exit code 1603).");
        ReDetect().Should().BeEmpty();
    }

    [Fact]
    public async Task Uninstalling_without_a_confirmation_does_nothing()
    {
        DetectRegisteredBundle();
        _dialogs.ConfirmUninstallAnswer = false;

        await _vm.UninstallCommand.ExecuteAsync(null);

        _gateway.Planned.Should().BeEmpty();
        _gateway.DetectCalls.Should().Be(0);
        _vm.CurrentState.Should().Be(State.Maintenance);
    }

    [Fact]
    public async Task The_registered_bundle_is_uninstalled_by_burn_and_the_cleanup_is_asked_first()
    {
        DetectRegisteredBundle();
        _cleanup.NeedsCleanupAnswer = true;

        await _vm.UninstallCommand.ExecuteAsync(null);
        _gateway.Raise(new ApplyCompleted(0));

        _gateway.Planned.Should().Equal(InstallerAction.Uninstall);
        _maintenance.MsiExecRuns.Should().BeEmpty();
        _dialogs.Shown.Should().Equal("ConfirmUninstall", $"ConfirmDeleteLeftovers:{Folder}");
        _vm.ExitCode.Should().Be(0);
        _vm.StatusMessage.Should().Be("Uninstall completed.");
        _gateway.DetectCalls.Should().Be(1);

        ReDetect().Should().Be(Removed);
    }

    [Fact]
    public async Task An_orphan_msi_whose_files_are_gone_reports_a_clean_removal()
    {
        DetectOrphanMsi();

        await _vm.UninstallCommand.ExecuteAsync(null);

        _maintenance.MsiExecRuns.Should().Equal("/x{msi-product}");
        _cleanup.Gates.Should().Equal(Folder);
        _dialogs.Shown.Should().NotContain(x => x.StartsWith("ConfirmDeleteLeftovers", StringComparison.Ordinal));
        ReDetect().Should().Be(Removed);
    }

    [Fact]
    public async Task Declining_the_cleanup_leaves_the_files_behind()
    {
        DetectOrphanMsi();
        _cleanup.NeedsCleanupAnswer = true;
        _dialogs.ConfirmDeleteLeftoversAnswer = false;
        _cleanup.Outcome = new LeftoverCleanupOutcome.Declined();

        await _vm.UninstallCommand.ExecuteAsync(null);

        _cleanup.Deletes.Should().Equal((Folder, false));
        ReDetect().Should().Be(Remains);
    }

    [Fact]
    public async Task A_delete_that_failed_is_reported_and_the_files_are_said_to_remain()
    {
        DetectOrphanMsi();
        _cleanup.NeedsCleanupAnswer = true;
        _cleanup.Outcome = new LeftoverCleanupOutcome.Failed("access denied");

        await _vm.UninstallCommand.ExecuteAsync(null);

        _dialogs.DeleteFailures.Should().Equal((Folder, "access denied"));
        ReDetect().Should().Be(Remains);
    }

    [Fact]
    public async Task A_drive_root_install_offers_and_deletes_the_root_not_a_relative_name()
    {
        // "D:" is the current directory on D:, so deleting it would take an unrelated tree with it.
        const string root = @"D:\";
        _gateway.Read["InstallFolder"] = root;
        _gateway.Numerics["WixBundleInstalled"] = 1;
        _location.Present.Add(root + "DevCleaner.exe");
        _gateway.Raise(new DetectionResult(0));
        _cleanup.NeedsCleanupAnswer = true;

        await _vm.UninstallCommand.ExecuteAsync(null);
        _gateway.Raise(new ApplyCompleted(0));

        _dialogs.Shown.Should().Contain($"ConfirmDeleteLeftovers:{root}");
        _cleanup.Deletes.Should().Equal((root, true));
    }

    [Fact]
    public void Update_plans_an_install_pass_so_burn_replaces_the_msi()
    {
        DetectRegisteredBundle();

        _vm.UpdateCommand.Execute(null);

        _gateway.Planned.Should().Equal(InstallerAction.Install);
        _vm.StatusMessage.Should().Be("Installing...");
        _vm.CurrentState.Should().Be(State.Progress);
    }

    private void DetectRegisteredBundle()
    {
        _gateway.Numerics["WixBundleInstalled"] = 1;
        _location.Present.Add(Exe);
        _gateway.Raise(new DetectionResult(0));
    }

    private void DetectOrphanMsi()
    {
        _gateway.Raise(new RelatedMsiPackageDetected("{msi-product}"));
        _gateway.Raise(new DetectionResult(0));
    }

    /// <summary>Runs the re-detect the route asked for and returns the line the wizard then showed.</summary>
    private string ReDetect()
    {
        _gateway.Raise(new DetectionResult(0));
        return _vm.StatusMessage;
    }
}
