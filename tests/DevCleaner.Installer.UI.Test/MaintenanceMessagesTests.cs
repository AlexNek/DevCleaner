using DevCleaner.Installer.Services;
using DevCleaner.Installer.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// Asserted against the strings the wizard showed before this refactor, character for character —
/// the helper exists only to carry them (<c>W37</c>, <c>D7</c>).
/// </summary>
public sealed class MaintenanceMessagesTests
{
    [Theory]
    [InlineData(true, true, " Use Repair to restore the files, or Uninstall to remove the registration.")]
    [InlineData(true, false, " Use Repair to restore the files.")]
    [InlineData(false, true, " Use Uninstall to remove the leftover registration, or Update to install this version.")]
    [InlineData(false, false, " Use Update to install this version.")]
    public void MaintenanceNotice_names_only_the_actions_the_page_offers(
        bool canRepair, bool canUninstall, string tail)
    {
        MaintenanceMessages.MaintenanceNotice("1.2.3", canRepair, canUninstall).Should().Be(
            "DevCleaner is registered on this computer (version 1.2.3), " +
            "but its files are missing - the folder was removed outside of Setup." + tail);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1602)]
    [InlineData(3010)]
    public void MsiExecResult_stays_silent_for_the_codes_that_are_not_failures(int exitCode) =>
        MaintenanceMessages.MsiExecResult(exitCode, "Uninstall").Should().BeNull();

    [Fact]
    public void MsiExecResult_reports_any_other_exit_code() =>
        MaintenanceMessages.MsiExecResult(1603, "Repair").Should()
            .Be("Repair did not complete (msiexec exit code 1603).");

    [Theory]
    [InlineData(true, "DevCleaner was removed from this computer.")]
    [InlineData(false, "The DevCleaner registration was removed, but some files remain.")]
    public void RemovalMessage_reports_what_the_uninstall_left(bool fullyRemoved, string expected) =>
        MaintenanceMessages.RemovalMessage(fullyRemoved).Should().Be(expected);

    [Theory]
    [InlineData(InstallerAction.Install, "Installing...")]
    [InlineData(InstallerAction.Repair, "Repairing...")]
    [InlineData(InstallerAction.Uninstall, "Uninstalling... Approve the Windows security prompt (UAC) if it appears.")]
    [InlineData(InstallerAction.UpdateReplace, "Updating...")]
    [InlineData(InstallerAction.Modify, "Working...")]
    [InlineData(InstallerAction.Layout, "Working...")]
    [InlineData(InstallerAction.Cache, "Working...")]
    [InlineData(InstallerAction.UnsafeUninstall, "Working...")]
    [InlineData(InstallerAction.UpdateReplaceEmbedded, "Working...")]
    public void PlanStartedText_labels_the_pass_being_planned(InstallerAction action, string expected) =>
        MaintenanceMessages.PlanStartedText(action).Should().Be(expected);

    [Theory]
    [InlineData(InstallerAction.Install, "Installing...")]
    [InlineData(InstallerAction.UpdateReplace, "Updating...")]
    [InlineData(InstallerAction.Repair, "Repairing...")]
    [InlineData(InstallerAction.Uninstall, "Uninstalling... Approve the Windows security prompt (UAC) if it appears.")]
    [InlineData(InstallerAction.Modify, "Installing...")]
    public void ApplyBeginText_never_resets_an_uninstall_or_repair(InstallerAction action, string expected) =>
        MaintenanceMessages.ApplyBeginText(action).Should().Be(expected);

    [Theory]
    [InlineData(InstallerAction.Repair, "Repair completed successfully.", "DevCleaner has been repaired successfully.")]
    [InlineData(InstallerAction.Install, "Installation completed successfully.", "DevCleaner has been successfully installed.")]
    [InlineData(InstallerAction.UpdateReplace, "Installation completed successfully.", "DevCleaner has been successfully installed.")]
    public void Success_and_finish_texts_follow_the_applied_pass(
        InstallerAction action, string status, string finish)
    {
        MaintenanceMessages.ApplySuccessText(action).Should().Be(status);
        MaintenanceMessages.FinishText(action).Should().Be(finish);
    }

    [Fact]
    public void The_two_shared_constants_are_the_ones_the_pages_show()
    {
        MaintenanceMessages.UninstallProgress.Should()
            .Be("Uninstalling... Approve the Windows security prompt (UAC) if it appears.");
        MaintenanceMessages.RepairCompleted.Should().Be("Repair completed successfully.");
        MaintenanceMessages.UninstallCompleted.Should().Be("Uninstall completed.");
    }

    [Theory]
    [InlineData(InstallerAction.Install, -2147024809, "Installation failed: 0x80070057")]
    [InlineData(InstallerAction.Uninstall, -3, "Uninstall failed: 0xFFFFFFFD")]
    [InlineData(InstallerAction.Repair, -3, "Repair failed: 0xFFFFFFFD")]
    public void Failure_lines_carry_the_pass_and_burn_status(
        InstallerAction action, int status, string expected) =>
        MaintenanceMessages.ApplyFailure(action, status).Should().Be(expected);

    [Fact]
    public void Detect_and_plan_lines_keep_their_hex_shapes()
    {
        MaintenanceMessages.DetectFailure(-1).Should().Be("Detection failed: 0xFFFFFFFF");
        MaintenanceMessages.PlanFailure(-1).Should().Be("Planning failed: 0xFFFFFFFF");
    }

    [Theory]
    [InlineData(null, "DevCleaner Setup")]
    [InlineData("", "DevCleaner Setup")]
    [InlineData("   ", "DevCleaner Setup")]
    [InlineData("2.1.0", "DevCleaner 2.1.0 Setup")]
    public void WindowTitle_falls_back_until_burn_reports_a_version(string? version, string expected) =>
        MaintenanceMessages.WindowTitle(version).Should().Be(expected);
}
