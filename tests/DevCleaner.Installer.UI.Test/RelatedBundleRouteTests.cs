using DevCleaner.Installer.Services;
using DevCleaner.Installer.ViewModels;
using FluentAssertions;
using Xunit;
using State = DevCleaner.Installer.ViewModels.InstallerViewModel.InstallerState;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The leftover related-bundle registration route (<c>E4</c>, <c>E9</c>): the ARP command is read,
/// split and started, and each of the three start outcomes — threw, produced no process, exited —
/// is reported its own way. The wizard stays on the maintenance page unless something actually ran.
/// </summary>
public sealed class RelatedBundleRouteTests
{
    private const string Command = "\"C:\\Fake\\Uninstall.exe\" /quiet /norestart";

    private readonly FakeGateway _gateway = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeMaintenance _maintenance = new();
    private readonly FakeCleanup _cleanup = new();
    private readonly InstallerViewModel _vm;

    public RelatedBundleRouteTests()
    {
        _maintenance.UninstallCommand = Command;
        _vm = new InstallerViewModel(
            _gateway, _dialogs, _maintenance, _cleanup, new FakeLauncher(), new FakeLocation());
        _gateway.Raise(new RelatedBundleDetected("{bundle-id}", "3.1.4"));
        _gateway.Raise(new DetectionResult(0));
    }

    [Fact]
    public async Task The_recorded_command_is_split_and_started_with_a_progress_line()
    {
        await _vm.UninstallCommand.ExecuteAsync(null);

        _maintenance.CommandQueries.Should().Equal("{bundle-id}");
        _maintenance.UninstallerRuns.Should().Equal((@"C:\Fake\Uninstall.exe", "/quiet /norestart"));
        _vm.CurrentState.Should().Be(State.Progress);
        _vm.ProgressPercent.Should().Be(0);
        _vm.StatusMessage.Should()
            .Be("Uninstalling... Approve the Windows security prompt (UAC) if it appears.");
        ReDetect().Should().Be("DevCleaner was removed from this computer.");
    }

    [Fact]
    public async Task A_registration_without_a_recorded_uninstaller_is_reported_and_stays()
    {
        _maintenance.UninstallCommand = null;

        await _vm.UninstallCommand.ExecuteAsync(null);

        _dialogs.Shown.Should().Contain("NotifyRelatedBundleNotFound");
        _maintenance.UninstallerRuns.Should().BeEmpty();
        _gateway.DetectCalls.Should().Be(0);
        _vm.CurrentState.Should().Be(State.Maintenance);
    }

    [Fact]
    public async Task An_uninstaller_that_threw_when_started_reports_its_own_message()
    {
        _maintenance.UninstallerResult = new InstallerUninstallResult.Failed("access denied");

        await _vm.UninstallCommand.ExecuteAsync(null);

        _dialogs.Shown.Should().Contain("NotifyUninstallerStartFailed");
        _dialogs.Warnings.Should().Equal("access denied");
        _gateway.DetectCalls.Should().Be(0);
        _vm.CurrentState.Should().Be(State.Maintenance);
    }

    [Fact]
    public async Task An_uninstaller_that_produced_no_process_reports_nothing()
    {
        _maintenance.UninstallerResult = new InstallerUninstallResult.NotStarted();

        await _vm.UninstallCommand.ExecuteAsync(null);

        _dialogs.Shown.Should().Contain("NotifyUninstallerNotStarted");
        _dialogs.Warnings.Should().BeEmpty();
        _gateway.DetectCalls.Should().Be(0);
    }

    [Fact]
    public async Task A_started_uninstaller_that_failed_never_offers_the_cleanup()
    {
        _maintenance.UninstallerResult = new InstallerUninstallResult.Started(1603);
        _cleanup.NeedsCleanupAnswer = true;

        await _vm.UninstallCommand.ExecuteAsync(null);

        _dialogs.Warnings.Should().Equal("Uninstall did not complete (msiexec exit code 1603).");
        _cleanup.Gates.Should().BeEmpty();
        ReDetect().Should().Be("The DevCleaner registration was removed, but some files remain.");
    }

    [Fact]
    public async Task A_leftover_registration_is_never_repaired()
    {
        _vm.CanRepair.Should().BeFalse();

        await _vm.RepairCommand.ExecuteAsync(null);

        _gateway.Planned.Should().BeEmpty();
        _maintenance.MsiExecRuns.Should().BeEmpty();
        _maintenance.UninstallerRuns.Should().BeEmpty();
    }

    private string ReDetect()
    {
        _gateway.Raise(new DetectionResult(0));
        return _vm.StatusMessage;
    }
}
