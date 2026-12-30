using DevCleaner.Installer.Services;
using DevCleaner.Installer.ViewModels;
using FluentAssertions;
using Xunit;
using State = DevCleaner.Installer.ViewModels.InstallerViewModel.InstallerState;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The wizard's page and maintenance-intent decisions on plain values, including the
/// non-empty-folder branch fed through the location seam and the prompt answers as
/// <see cref="InstallerPromptChoice"/> (<c>W11</c>).
/// </summary>
public sealed class WizardFlowTests
{
    private readonly WizardFlow _flow = new();

    [Theory]
    [InlineData(State.Welcome, true, State.License)]
    [InlineData(State.License, false, State.License)]        // the license guard stays put
    [InlineData(State.License, true, State.Directory)]
    [InlineData(State.Maintenance, true, State.Maintenance)] // no next from the maintenance page
    [InlineData(State.Progress, true, State.Progress)]
    public void Next_walks_the_pages(State current, bool accepted, State expected) =>
        _flow.Next(current, accepted).Should().Be(expected);

    [Theory]
    [InlineData(State.Welcome, true, State.Maintenance)]     // entered via "another folder"
    [InlineData(State.Welcome, false, State.Welcome)]        // a fresh machine has nowhere to go back to
    [InlineData(State.License, true, State.Welcome)]
    [InlineData(State.Directory, false, State.License)]
    [InlineData(State.Finish, true, State.Finish)]
    public void Back_returns_through_the_pages(State current, bool existing, State expected) =>
        _flow.Back(current, existing).Should().Be(expected);

    [Theory]
    [InlineData(false, InstallerPromptChoice.None, State.Progress)]      // an empty folder needs no answer
    [InlineData(true, InstallerPromptChoice.Yes, State.Progress)]
    [InlineData(true, InstallerPromptChoice.No, State.Directory)]
    [InlineData(true, InstallerPromptChoice.Cancel, State.Directory)]
    [InlineData(true, InstallerPromptChoice.None, State.Directory)]
    [InlineData(true, InstallerPromptChoice.Ok, State.Directory)]
    public void StartInstall_stays_on_the_folder_page_until_the_prompt_is_answered_yes(
        bool occupied, InstallerPromptChoice answer, State expected) =>
        _flow.StartInstall(occupied, answer).Should().Be(expected);

    [Theory]
    [InlineData(true, true, WizardFlow.Intent.PlanBundle)]   // this bundle wins: Burn maintains it
    [InlineData(true, false, WizardFlow.Intent.PlanBundle)]
    [InlineData(false, true, WizardFlow.Intent.RelatedMsi)]
    [InlineData(false, false, WizardFlow.Intent.None)]
    public void ChooseRepair_picks_the_route_the_machine_offers(
        bool installed, bool hasMsi, WizardFlow.Intent expected) =>
        _flow.ChooseRepair(installed, hasMsi).Should().Be(expected);

    [Theory]
    [InlineData(true, true, true, WizardFlow.Intent.PlanBundle)]
    [InlineData(false, true, true, WizardFlow.Intent.RelatedBundle)]
    [InlineData(false, false, true, WizardFlow.Intent.RelatedMsi)]
    [InlineData(false, false, false, WizardFlow.Intent.None)]
    public void ChooseUninstall_prefers_the_bundle_then_the_leftover_registration(
        bool installed, bool hasBundleId, bool hasMsi, WizardFlow.Intent expected) =>
        _flow.ChooseUninstall(installed, hasBundleId, hasMsi).Should().Be(expected);

    [Theory]
    [InlineData(true, InstallerAction.Install, true)]
    [InlineData(true, InstallerAction.Repair, false)]
    [InlineData(true, InstallerAction.Uninstall, false)]
    [InlineData(true, InstallerAction.UpdateReplace, false)]
    [InlineData(false, InstallerAction.Install, false)]
    public void Only_an_install_leaves_an_application_to_launch(
        bool requested, InstallerAction action, bool expected) =>
        _flow.LaunchesApplication(requested, action).Should().Be(expected);
}
