using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class UpdateInfoBarViewModelTests
{
    private const string ChangelogUrl = "https://test.example.com/releases/tag/v1.2.3";

    [Fact]
    public void An_available_update_opens_the_bar_with_version_and_changelog()
    {
        var updates = new FakeUpdateService();
        var vm = new UpdateInfoBarViewModel(updates, new FakeShellService());

        updates.RaiseUpdateCheck(new UpdateCheckResult(true, new Version(1, 2, 3), "https://test.example.com/setup.exe", ChangelogUrl));

        vm.IsOpen.Should().BeTrue();
        vm.Message.Should().Be("Version 1.2.3 is available.");
        vm.ChangelogUrl.Should().Be(ChangelogUrl);
        vm.HasChangelog.Should().BeTrue();
        vm.CanClose.Should().BeTrue();
        vm.CanInstall.Should().BeTrue();
    }

    [Fact]
    public void An_available_update_without_changelog_has_no_link()
    {
        var updates = new FakeUpdateService();
        var vm = new UpdateInfoBarViewModel(updates, new FakeShellService());

        updates.RaiseUpdateCheck(new UpdateCheckResult(true, null, "https://test.example.com/setup.exe", null));

        vm.IsOpen.Should().BeTrue();
        vm.Message.Should().Be("A new version is available.");
        vm.HasChangelog.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void Only_a_confirmed_successful_check_without_update_closes_the_bar(
        bool reportErrors, bool isError, bool expectedOpen)
    {
        var updates = new FakeUpdateService();
        var vm = new UpdateInfoBarViewModel(updates, new FakeShellService());
        updates.RaiseUpdateCheck(new UpdateCheckResult(true, new Version(1, 2, 3), "https://test.example.com/setup.exe", ChangelogUrl));

        updates.RaiseUpdateCheck(new UpdateCheckResult(false, null, null, null), reportErrors, isError);

        vm.IsOpen.Should().Be(expectedOpen);
        vm.ChangelogUrl.Should().Be(expectedOpen ? ChangelogUrl : null);
    }

    [Fact]
    public void Install_command_delegates_to_the_update_service()
    {
        var updates = new FakeUpdateService();
        var vm = new UpdateInfoBarViewModel(updates, new FakeShellService());

        vm.InstallUpdateCommand.Execute(null);

        updates.InstallCalls.Should().Be(1);
    }

    [Fact]
    public void View_release_notes_opens_the_changelog_url_and_ignores_a_missing_one()
    {
        var updates = new FakeUpdateService();
        var shell = new FakeShellService();
        var vm = new UpdateInfoBarViewModel(updates, shell);

        vm.ViewReleaseNotesCommand.Execute(null);
        shell.OpenedUrls.Should().BeEmpty();

        updates.RaiseUpdateCheck(new UpdateCheckResult(true, new Version(1, 2, 3), "https://test.example.com/setup.exe", ChangelogUrl));
        vm.ViewReleaseNotesCommand.Execute(null);
        shell.OpenedUrls.Should().Equal(ChangelogUrl);
    }

    [Fact]
    public void Download_progress_updates_message_and_progress_text()
    {
        var updates = new FakeUpdateService();
        var vm = new UpdateInfoBarViewModel(updates, new FakeShellService());
        updates.RaiseUpdateCheck(new UpdateCheckResult(true, new Version(1, 2, 3), "https://test.example.com/setup.exe", ChangelogUrl));

        updates.RaiseInstallProgress(new InstallProgressEventArgs(InstallProgressState.Downloading));
        vm.IsDownloading.Should().BeTrue();
        vm.CanClose.Should().BeFalse();
        vm.CanInstall.Should().BeFalse();
        vm.Message.Should().Be("Downloading update…");
        vm.ProgressText.Should().Be("Starting…");

        updates.RaiseInstallProgress(new InstallProgressEventArgs(InstallProgressState.DownloadProgress, progressPercent: 42));
        vm.ProgressText.Should().Be("42%");
        vm.Message.Should().Be("Downloading update… 42%");

        updates.RaiseInstallProgress(new InstallProgressEventArgs(InstallProgressState.Launching));
        vm.IsDownloading.Should().BeTrue();
        vm.ProgressText.Should().Be("Installing…");
        vm.Message.Should().Be("Launching installer…");
    }

    [Fact]
    public void Install_failure_shows_the_error_and_allows_dismissal_back_to_the_available_message()
    {
        var updates = new FakeUpdateService();
        var vm = new UpdateInfoBarViewModel(updates, new FakeShellService());
        updates.RaiseUpdateCheck(new UpdateCheckResult(true, new Version(1, 2, 3), "https://test.example.com/setup.exe", ChangelogUrl));
        updates.RaiseInstallProgress(new InstallProgressEventArgs(InstallProgressState.Downloading));

        updates.RaiseInstallProgress(new InstallProgressEventArgs(InstallProgressState.Failed, "Download failed."));

        vm.IsDownloading.Should().BeFalse();
        vm.HasError.Should().BeTrue();
        vm.ErrorMessage.Should().Be("Download failed.");
        vm.Message.Should().Be("Update failed");
        vm.CanClose.Should().BeTrue();

        vm.DismissErrorCommand.Execute(null);

        vm.HasError.Should().BeFalse();
        vm.ErrorMessage.Should().BeEmpty();
        vm.Message.Should().Be("Version 1.2.3 is available.");
    }

    [Fact]
    public void Install_failure_without_a_message_uses_the_fallback_text()
    {
        var updates = new FakeUpdateService();
        var vm = new UpdateInfoBarViewModel(updates, new FakeShellService());

        updates.RaiseInstallProgress(new InstallProgressEventArgs(InstallProgressState.Failed));

        vm.HasError.Should().BeTrue();
        vm.ErrorMessage.Should().Be("Update failed. Please try again or download manually.");
    }
}
