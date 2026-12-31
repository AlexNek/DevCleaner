using DevCleaner.Installer.Services;
using DevCleaner.Installer.ViewModels;
using FluentAssertions;
using Xunit;
using State = DevCleaner.Installer.ViewModels.InstallerViewModel.InstallerState;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The page commands and the prompts they ask through (<c>W11</c>, <c>W23</c>): the answers come
/// back as <see cref="InstallerPromptChoice"/>, and a cancelled picker or a declined confirmation
/// must leave the wizard exactly where it was.
/// </summary>
public sealed class InstallerWizardPromptTests
{
    private const string Folder = @"C:\Fake\DevCleaner";

    private readonly FakeGateway _gateway = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeLocation _location = new();
    private readonly InstallerViewModel _vm;

    public InstallerWizardPromptTests() =>
        _vm = new InstallerViewModel(
            _gateway, _dialogs, new FakeMaintenance(), new FakeCleanup(), new FakeLauncher(), _location);

    [Fact]
    public void An_empty_folder_needs_no_answer_before_the_install_is_planned()
    {
        _vm.CurrentState = State.Directory;
        _vm.CreateDesktopShortcut = true;
        _vm.LaunchAfterInstall = false;

        _vm.NavigateNextCommand.Execute(null);

        _dialogs.Shown.Should().BeEmpty();
        _gateway.Planned.Should().Equal(InstallerAction.Install);
        _gateway.SetStrings["InstallFolder"].Should().Be(Folder);
        _gateway.SetNumerics["InstallDesktopShortcut"].Should().Be(1);
        _gateway.SetNumerics["LaunchAfterInstall"].Should().Be(0);
        _vm.StatusMessage.Should().Be("Installing...");
        _vm.CurrentState.Should().Be(State.Progress);
    }

    [Fact]
    public void A_drive_root_is_refused_before_anything_is_planned()
    {
        const string root = @"D:\";
        _vm.CurrentState = State.Directory;
        _vm.InstallFolder = root;
        _location.Existing.Add(root);
        _location.NonEmpty.Add(root); // an occupied root still gets the refusal, not the overwrite prompt

        _vm.NavigateNextCommand.Execute(null);

        _dialogs.Shown.Should().Equal($"NotifyInstallFolderIsRoot:{root}");
        _gateway.Planned.Should().BeEmpty();
        _gateway.SetStrings.Should().NotContainKey("InstallFolder");
        _vm.CurrentState.Should().Be(State.Directory);
    }

    [Fact]
    public void A_bare_drive_becomes_the_root_and_is_refused_too()
    {
        const string root = @"D:\";
        _vm.CurrentState = State.Directory;
        _vm.InstallFolder = "D:";

        _vm.NavigateNextCommand.Execute(null);

        _vm.InstallFolder.Should().Be(root);
        _dialogs.Shown.Should().Equal($"NotifyInstallFolderIsRoot:{root}");
        _gateway.Planned.Should().BeEmpty();
    }

    [Fact]
    public void A_folder_inside_the_drive_is_still_accepted_and_forwarded()
    {
        _vm.CurrentState = State.Directory;
        _vm.InstallFolder = @"D:\DevCleaner\";

        _vm.NavigateNextCommand.Execute(null);

        _vm.InstallFolder.Should().Be(@"D:\DevCleaner");
        _gateway.SetStrings["InstallFolder"].Should().Be(@"D:\DevCleaner");
        _gateway.Planned.Should().Equal(InstallerAction.Install);
    }

    [Theory]
    [InlineData(InstallerPromptChoice.Yes, State.Progress, 1)]
    [InlineData(InstallerPromptChoice.No, State.Directory, 0)]
    [InlineData(InstallerPromptChoice.Cancel, State.Directory, 0)]
    [InlineData(InstallerPromptChoice.Ok, State.Directory, 0)]
    [InlineData(InstallerPromptChoice.None, State.Directory, 0)]
    public void A_folder_that_holds_files_waits_for_the_answer(
        InstallerPromptChoice answer, State expected, int planned)
    {
        _location.Existing.Add(Folder);
        _location.NonEmpty.Add(Folder);
        _dialogs.OverwriteAnswer = answer;
        _vm.CurrentState = State.Directory;

        _vm.NavigateNextCommand.Execute(null);

        _vm.CurrentState.Should().Be(expected);
        _gateway.Planned.Should().HaveCount(planned);
        _dialogs.Shown.Should().Contain($"ConfirmOverwriteInstallFolder:{Folder}");
    }

    [Fact]
    public void Cancel_keeps_the_user_exit_code_and_only_closes_after_confirmation()
    {
        var closes = 0;
        _vm.CloseRequested += () => closes++;
        _dialogs.ConfirmCancelAnswer = false;

        _vm.CancelCommand.Execute(null);
        closes.Should().Be(0);

        _dialogs.ConfirmCancelAnswer = true;
        _vm.CancelCommand.Execute(null);

        closes.Should().Be(1);
        _vm.ExitCode.Should().Be(1602);
        _dialogs.Shown.Should().Contain("ConfirmCancel");
    }

    [Fact]
    public void The_failure_page_closes_without_asking_anything()
    {
        var closes = 0;
        _vm.CloseRequested += () => closes++;

        _vm.CloseCommand.Execute(null);

        closes.Should().Be(1);
        _dialogs.Shown.Should().BeEmpty();
    }

    [Fact]
    public void A_cancelled_folder_picker_keeps_the_path()
    {
        _vm.BrowseFolderCommand.Execute(null);
        _vm.InstallFolder.Should().Be(Folder);
        _dialogs.Shown.Should().Contain($"BrowseFolder:Select install location:{Folder}");

        _dialogs.BrowseAnswer = @"C:\Fake\Elsewhere";
        _vm.BrowseFolderCommand.Execute(null);

        _vm.InstallFolder.Should().Be(@"C:\Fake\Elsewhere");
    }

    [Fact]
    public void Navigating_walks_the_pages_and_the_license_guard_holds()
    {
        _vm.CurrentState = State.Welcome;
        _vm.NavigateNextCommand.Execute(null);
        _vm.CurrentState.Should().Be(State.License);

        _vm.NavigateNextCommand.Execute(null);
        _vm.CurrentState.Should().Be(State.License);

        _vm.LicenseAccepted = true;
        _vm.NavigateNextCommand.Execute(null);
        _vm.CurrentState.Should().Be(State.Directory);

        _vm.NavigateBackCommand.Execute(null);
        _vm.CurrentState.Should().Be(State.License);
    }

    [Fact]
    public void Starting_over_returns_to_the_first_page()
    {
        _vm.CurrentState = State.Failed;

        _vm.FreshInstallCommand.Execute(null);

        _vm.CurrentState.Should().Be(State.Welcome);
    }
}
