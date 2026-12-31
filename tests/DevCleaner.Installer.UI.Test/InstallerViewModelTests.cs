using DevCleaner.Installer.Services;
using DevCleaner.Installer.ViewModels;
using FluentAssertions;
using Xunit;
using State = DevCleaner.Installer.ViewModels.InstallerViewModel.InstallerState;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The engine side of the wizard state machine: what Burn's callbacks turn into and what the
/// view model asks the engine for, played through <see cref="FakeGateway"/> so no engine,
/// window or dispatcher is involved (<c>W8</c>, <c>W10</c>).
/// </summary>
public sealed class InstallerViewModelTests
{
    private const string Folder = @"C:\Fake\DevCleaner";
    private const string Exe = Folder + "\\DevCleaner.exe";

    private readonly FakeGateway _gateway = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeMaintenance _maintenance = new();
    private readonly FakeCleanup _cleanup = new();
    private readonly FakeLauncher _launcher = new();
    private readonly FakeLocation _location = new();
    private readonly InstallerViewModel _vm;

    public InstallerViewModelTests() =>
        _vm = new InstallerViewModel(_gateway, _dialogs, _maintenance, _cleanup, _launcher, _location);

    [Fact]
    public void The_wizard_waits_on_the_initializing_page_until_detection_reports()
    {
        _vm.CurrentState.Should().Be(State.Initializing);
        _vm.ExitCode.Should().Be(1602);
        _vm.InstallFolder.Should().Be(Folder);
        _vm.WindowTitle.Should().Be("DevCleaner Setup");
        _vm.HasStatusMessage.Should().BeFalse();
        _vm.LaunchAfterInstall.Should().BeTrue();
    }

    [Fact]
    public void The_caption_takes_the_version_burn_reported_at_startup()
    {
        var gateway = new FakeGateway();
        gateway.Variables["WixBundleVersion"] = "2.1.0";

        var vm = new InstallerViewModel(gateway, _dialogs, _maintenance, _cleanup, _launcher, _location);

        vm.WindowTitle.Should().Be("DevCleaner 2.1.0 Setup");
    }

    [Fact]
    public void A_failed_detection_reports_burn_status_on_the_failure_page()
    {
        _gateway.Raise(new DetectionResult(-1));

        _vm.StatusMessage.Should().Be("Detection failed: 0xFFFFFFFF");
        _vm.HasStatusMessage.Should().BeTrue();
        _vm.CurrentState.Should().Be(State.Failed);
    }

    [Fact]
    public void Detection_uses_the_folder_burn_resolved_and_offers_maintenance()
    {
        _gateway.Read["InstallFolder"] = Folder + "\\";
        _gateway.Numerics["WixBundleInstalled"] = 1;
        _location.Present.Add(Exe);

        _gateway.Raise(new DetectionResult(0));

        _vm.InstallFolder.Should().Be(Folder);
        _vm.IsExistingInstall.Should().BeTrue();
        _vm.IsAppPresent.Should().BeTrue();
        _vm.CanRepair.Should().BeTrue();
        _vm.CanUninstall.Should().BeTrue();
        _vm.InstalledVersion.Should().Be("9.9.9");
        _vm.CurrentState.Should().Be(State.Maintenance);
        _maintenance.ExeVersionReads.Should().Equal(Exe);
        _gateway.SetStrings.Should().NotContainKey("InstallFolder");
    }

    [Fact]
    public void An_install_recorded_at_a_drive_root_keeps_that_folder_absolute_for_the_whole_pass()
    {
        // Trimming "D:\" to "D:" left a value Windows reads as the current directory on D:, which
        // every later folder read, the MSI property and the leftover delete would then act on.
        _gateway.Read["InstallFolder"] = @"D:\";
        _gateway.Numerics["WixBundleInstalled"] = 1;
        _location.Present.Add(@"D:\DevCleaner.exe");

        _gateway.Raise(new DetectionResult(0));

        _vm.IsAppPresent.Should().BeTrue();
        _maintenance.ExeVersionReads.Should().Equal(@"D:\DevCleaner.exe");
        _vm.InstallFolder.Should().Be(@"D:\");

        _vm.CurrentState = State.Finish;
        _vm.NavigateNextCommand.Execute(null);

        _launcher.Launched.Should().Equal(@"D:\DevCleaner.exe");
    }

    [Fact]
    public void A_recorded_folder_that_no_longer_exists_is_replaced_and_published()
    {
        _gateway.Read["InstallFolder"] = @"C:\Fake\Gone";

        _gateway.Raise(new DetectionResult(0));

        _vm.InstallFolder.Should().Be(Folder);
        _gateway.SetStrings["InstallFolder"].Should().Be(Folder);
        _vm.CurrentState.Should().Be(State.Welcome);
    }

    [Fact]
    public void A_finished_plan_applies_with_the_window_the_dialogs_own()
    {
        _gateway.Raise(new PlanCompleted(0));

        _gateway.AppliedTo.Should().Equal(_dialogs.MainWindowHandle);
    }

    [Fact]
    public void A_plan_that_failed_shows_the_planning_line_and_never_applies()
    {
        _gateway.Raise(new PlanCompleted(-1));

        _vm.StatusMessage.Should().Be("Planning failed: 0xFFFFFFFF");
        _vm.CurrentState.Should().Be(State.Failed);
        _gateway.AppliedTo.Should().BeEmpty();
    }

    [Fact]
    public void An_apply_that_refused_to_start_is_reported_instead_of_hanging_on_the_bar()
    {
        _gateway.ApplyThrows = "burn said no";

        _gateway.Raise(new PlanCompleted(0));

        _vm.StatusMessage.Should().Be("Installation could not start: burn said no");
        _vm.CurrentState.Should().Be(State.Failed);
    }

    [Fact]
    public void The_apply_pass_resets_the_bar_and_then_follows_the_engine()
    {
        _vm.CurrentState = State.Directory;
        _vm.NavigateNextCommand.Execute(null);
        _vm.ProgressPercent = 90;

        _gateway.Raise(new ApplyStarted());
        _vm.ProgressPercent.Should().Be(0);
        _vm.StatusMessage.Should().Be("Installing...");
        _vm.CurrentState.Should().Be(State.Progress);

        _gateway.Raise(new ExecuteProgress(42));
        _vm.ProgressPercent.Should().Be(42);
    }

    [Fact]
    public void A_successful_install_ends_on_the_finish_page_and_launches_on_close()
    {
        _vm.CurrentState = State.Directory;
        _vm.NavigateNextCommand.Execute(null);
        _location.Present.Add(Exe);
        // The page stays on Progress until the callback moves it: assigning Finish here would make
        // the assertion below prove nothing about OnApplyComplete.

        _gateway.Raise(new ApplyCompleted(0));
        _vm.ExitCode.Should().Be(0);
        _vm.CurrentState.Should().Be(State.Finish);
        _vm.FinishMessage.Should().Be("DevCleaner has been successfully installed.");
        _vm.ShowLaunchOption.Should().BeTrue();

        _vm.NavigateNextCommand.Execute(null);
        _launcher.Launched.Should().Equal(Exe);
    }

    [Fact]
    public void A_failed_apply_carries_burn_status_into_the_exit_code()
    {
        _gateway.Raise(new ApplyCompleted(-2147024809));

        _vm.ExitCode.Should().Be(-2147024809);
        _vm.StatusMessage.Should().Be("Installation failed: 0x80070057");
        _vm.CurrentState.Should().Be(State.Failed);
        _launcher.Launched.Should().BeEmpty();
    }
}
