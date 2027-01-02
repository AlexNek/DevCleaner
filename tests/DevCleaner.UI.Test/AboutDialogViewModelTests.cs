using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class AboutDialogViewModelTests
{
    [Fact]
    public void A_missing_last_check_hides_the_status_and_keeps_the_check_button()
    {
        var updates = new FakeUpdateService { LastCheck = null };

        var vm = new AboutDialogViewModel(updates, new FakeShellService());

        vm.IsStatusVisible.Should().BeFalse();
        vm.IsCheckButtonVisible.Should().BeTrue();
        vm.IsUpdateNowVisible.Should().BeFalse();
    }

    [Fact]
    public void An_available_update_on_construction_shows_the_version_and_the_update_button()
    {
        var updates = new FakeUpdateService
        {
            LastCheck = new UpdateCheckResult(true, new Version(1, 2, 3), "https://test.example.com/setup.exe", null),
        };

        var vm = new AboutDialogViewModel(updates, new FakeShellService());

        vm.IsStatusVisible.Should().BeTrue();
        vm.StatusText.Should().Be("A new version (1.2.3) is available.");
        vm.IsCheckButtonVisible.Should().BeFalse();
        vm.IsUpdateNowVisible.Should().BeTrue();
    }

    [Fact]
    public void An_available_update_without_a_version_uses_the_generic_text()
    {
        var updates = new FakeUpdateService();
        var vm = new AboutDialogViewModel(updates, new FakeShellService());

        updates.RaiseUpdateCheck(new UpdateCheckResult(true, null, null, null));

        vm.StatusText.Should().Be("A new version is available.");
        vm.IsUpdateNowVisible.Should().BeTrue();
    }

    [Fact]
    public void An_up_to_date_check_shows_the_confirmation_and_keeps_only_the_check_button()
    {
        var updates = new FakeUpdateService();
        var vm = new AboutDialogViewModel(updates, new FakeShellService());

        updates.RaiseUpdateCheck(new UpdateCheckResult(false, null, null, null));

        vm.StatusText.Should().Be("You're up to date.");
        vm.IsCheckButtonVisible.Should().BeTrue();
        vm.IsUpdateNowVisible.Should().BeFalse();
    }

    [Fact]
    public void A_failed_check_reports_the_error_and_hides_the_update_button()
    {
        var updates = new FakeUpdateService();
        var vm = new AboutDialogViewModel(updates, new FakeShellService());

        updates.RaiseUpdateCheck(new UpdateCheckResult(false, null, null, null) { ErrorMessage = "no feed" });

        vm.StatusText.Should().Be("Could not check for updates: no feed");
        vm.IsCheckButtonVisible.Should().BeTrue();
        vm.IsUpdateNowVisible.Should().BeFalse();
    }

    [Fact]
    public void Check_command_reports_a_checking_state_and_calls_the_service_with_report_errors()
    {
        var updates = new FakeUpdateService();
        var vm = new AboutDialogViewModel(updates, new FakeShellService());

        vm.CheckForUpdatesCommand.Execute(null);

        vm.StatusText.Should().Be("Checking for updates…");
        vm.IsStatusVisible.Should().BeTrue();
        updates.Checks.Should().Equal(true);
    }

    [Fact]
    public void Install_update_command_delegates_to_the_update_service()
    {
        var updates = new FakeUpdateService();
        var vm = new AboutDialogViewModel(updates, new FakeShellService());

        vm.InstallUpdateCommand.Execute(null);

        updates.InstallCalls.Should().Be(1);
    }

    [Fact]
    public void Repository_and_documentation_commands_open_the_matching_urls()
    {
        var shell = new FakeShellService();
        var vm = new AboutDialogViewModel(new FakeUpdateService(), shell);

        vm.OpenRepositoryCommand.Execute(null);
        vm.OpenDocumentationCommand.Execute(null);

        shell.OpenedUrls.Should().Equal(
            DevCleaner.UI.Services.AppInfo.RepositoryUrl,
            DevCleaner.UI.Services.AppInfo.DocumentationUrl);
    }

    [Fact]
    public void A_link_that_cannot_be_opened_shows_the_reason_on_the_status_line()
    {
        var shell = new FakeShellService { FailureMessage = "boom" };
        // LastCheck is null here, the state where the constructor hides the status line altogether.
        var vm = new AboutDialogViewModel(new FakeUpdateService(), shell);
        vm.IsStatusVisible.Should().BeFalse();

        vm.OpenRepositoryCommand.Execute(null);

        vm.StatusText.Should().Be("Could not open link: boom");
        vm.IsStatusVisible.Should().BeTrue();
        shell.OpenedUrls.Should().BeEmpty();

        // Reset so the assertion below tests OpenDocumentationCommand in isolation.
        vm.StatusText = "";
        vm.IsStatusVisible = false;

        vm.OpenDocumentationCommand.Execute(null);

        vm.StatusText.Should().Be("Could not open link: boom");
        vm.IsStatusVisible.Should().BeTrue();
    }

    [Fact]
    public void Close_command_raises_the_close_requested_event()
    {
        var vm = new AboutDialogViewModel(new FakeUpdateService(), new FakeShellService());
        var raised = 0;
        vm.CloseRequested += () => raised++;

        vm.CloseCommand.Execute(null);

        raised.Should().Be(1);
    }

    [Fact]
    public void Dispose_unsubscribes_from_the_completion_event()
    {
        var updates = new FakeUpdateService();
        var vm = new AboutDialogViewModel(updates, new FakeShellService());

        vm.Dispose();
        updates.RaiseUpdateCheck(new UpdateCheckResult(true, new Version(9, 9, 9), null, null));

        vm.StatusText.Should().NotBe("A new version (9.9.9) is available.");
        vm.IsUpdateNowVisible.Should().BeFalse();
    }
}
