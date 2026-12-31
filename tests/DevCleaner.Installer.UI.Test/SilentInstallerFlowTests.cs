using DevCleaner.Installer.Services;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The headless detect → plan → apply → quit sequence (<c>E5</c>, <c>W28</c>): the owner handle and
/// the mapped action the bootstrapper application produced reach the engine, the status mapping is
/// unchanged, and the relaunch decision and its operator-log lines are the ones the log file holds.
/// </summary>
public sealed class SilentInstallerFlowTests
{
    private const string Folder = @"C:\Fake\DevCleaner";
    private const string Exe = Folder + "\\DevCleaner.exe";
    private static readonly IntPtr Handle = (IntPtr)0x42;

    private readonly FakeGateway _gateway = new();
    private readonly FakeLauncher _launcher = new();
    private readonly FakeLocation _location = new();
    private readonly FakeLog _log = new();
    private readonly List<int> _completed = new();
    private readonly SilentInstallerFlow _flow;

    public SilentInstallerFlowTests()
    {
        _flow = new SilentInstallerFlow(_gateway, _launcher, _location, _log, relaunchAfterInstall: true);
        _flow.Completed += _completed.Add;
    }

    [Fact]
    public void Start_detects_and_then_plans_the_action_the_bootstrapper_mapped()
    {
        _flow.Start(Handle, InstallerAction.UpdateReplace);

        _gateway.DetectCalls.Should().Be(1);
        _gateway.Planned.Should().BeEmpty();

        _gateway.Raise(new DetectionResult(0));
        _gateway.Planned.Should().Equal(InstallerAction.UpdateReplace);
    }

    [Fact]
    public void Apply_gets_the_owner_handle_that_start_was_given()
    {
        _flow.Start(Handle, InstallerAction.Install);
        _gateway.Raise(new DetectionResult(0));

        _gateway.Raise(new PlanCompleted(0));

        _gateway.AppliedTo.Should().Equal(Handle);
        _completed.Should().BeEmpty();
    }

    [Fact]
    public void A_detect_that_failed_quits_with_burn_status_and_never_plans()
    {
        _flow.Start(Handle, InstallerAction.Install);
        _gateway.Raise(new DetectionResult(-5));

        _completed.Should().Equal(-5);
        _gateway.Planned.Should().BeEmpty();
    }

    [Fact]
    public void A_plan_that_failed_quits_with_burn_status_and_never_applies()
    {
        _flow.Start(Handle, InstallerAction.Repair);
        _gateway.Raise(new DetectionResult(0));

        _gateway.Raise(new PlanCompleted(-2147024809));

        _completed.Should().Equal(-2147024809);
        _gateway.AppliedTo.Should().BeEmpty();
    }

    [Fact]
    public void A_successful_apply_reports_zero_and_logs_the_result_line()
    {
        _gateway.Read["InstallFolder"] = Folder;
        _flow.Start(Handle, InstallerAction.Install);
        _gateway.Raise(new DetectionResult(0));
        _gateway.Raise(new PlanCompleted(0));

        _gateway.Raise(new ApplyCompleted(0));

        _completed.Should().Equal(0);
        _log.Lines.Should().Equal(
            "ApplyComplete status=0 relaunch=True",
            $"relaunch: folder='{Folder}' exe='{Exe}' exists=False");
        _launcher.Detached.Should().BeEmpty();
    }

    [Fact]
    public void A_successful_update_relaunches_the_installed_application_through_the_launcher()
    {
        _gateway.Read["InstallFolder"] = Folder;
        _location.Present.Add(Exe);
        _flow.Start(Handle, InstallerAction.UpdateReplace);
        _gateway.Raise(new DetectionResult(0));
        _gateway.Raise(new PlanCompleted(0));

        _gateway.Raise(new ApplyCompleted(0));

        _completed.Should().Equal(0);
        _launcher.Detached.Should().Equal(Exe);
        _log.Lines.Should().Equal(
            "ApplyComplete status=0 relaunch=True",
            $"relaunch: folder='{Folder}' exe='{Exe}' exists=True",
            "relaunch started via cmd.");
    }

    [Fact]
    public void An_unresolved_install_folder_is_logged_as_empty_and_starts_nothing()
    {
        _gateway.Read["InstallFolder"] = null;
        _flow.Start(Handle, InstallerAction.UpdateReplace);

        _gateway.Raise(new ApplyCompleted(0));

        _log.Lines.Should().Contain("relaunch: folder='' exe='' exists=False");
        _launcher.Detached.Should().BeEmpty();
    }

    [Fact]
    public void The_folder_burn_resolved_keeps_its_trailing_separator_in_the_log_and_is_trimmed_for_the_exe()
    {
        _gateway.Read["InstallFolder"] = Folder + "\\";
        _location.Present.Add(Exe);
        _flow.Start(Handle, InstallerAction.UpdateReplace);

        _gateway.Raise(new ApplyCompleted(0));

        _log.Lines.Should().Contain($"relaunch: folder='{Folder}\\' exe='{Exe}' exists=True");
        _launcher.Detached.Should().Equal(Exe);
    }

    [Fact]
    public void A_relaunch_that_threw_is_logged_and_leaves_the_exit_code_alone()
    {
        _gateway.Read["InstallFolder"] = Folder;
        _location.Present.Add(Exe);
        _launcher.DetachedThrows = "refused";
        _flow.Start(Handle, InstallerAction.UpdateReplace);

        _gateway.Raise(new ApplyCompleted(3010));

        _completed.Should().Equal(3010);
        _log.Lines.Last().Should().StartWith("relaunch ERROR: System.InvalidOperationException: refused");
    }

    [Fact]
    public void A_failed_apply_never_relaunches_even_when_the_switch_was_given()
    {
        _gateway.Read["InstallFolder"] = Folder;
        _location.Present.Add(Exe);
        _flow.Start(Handle, InstallerAction.UpdateReplace);

        _gateway.Raise(new ApplyCompleted(-1));

        _completed.Should().Equal(-1);
        _launcher.Detached.Should().BeEmpty();
        _log.Lines.Should().Equal("ApplyComplete status=-1 relaunch=True");
    }

    [Fact]
    public void Without_the_switch_the_result_line_says_so_and_nothing_is_relaunched()
    {
        var gateway = new FakeGateway();
        var launcher = new FakeLauncher();
        var log = new FakeLog();
        var completed = new List<int>();
        var flow = new SilentInstallerFlow(gateway, launcher, _location, log, relaunchAfterInstall: false);
        flow.Completed += completed.Add;
        _location.Present.Add(Exe);
        flow.Start(Handle, InstallerAction.UpdateReplace);

        gateway.Raise(new ApplyCompleted(0));

        log.Lines.Should().Equal("ApplyComplete status=0 relaunch=False");
        // This flow has its own gateway, so only its own completion event can answer for the code.
        completed.Should().Equal(0);
        launcher.Detached.Should().BeEmpty();
    }
}
