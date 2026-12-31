using System.IO;
using DevCleaner.Installer.Services;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The leftover-cleanup service on temp folders only: the gate that decides whether the
/// wizard may ask, and each of the three answers <see cref="ILeftoverCleanupService.DeleteLeftovers"/>
/// can give (<c>W23</c>, <c>E8</c>).
/// </summary>
public sealed class LeftoverCleanupServiceTests
{
    private static LeftoverCleanupService Service() => new(new InstallLocationService());

    [Fact]
    public void NeedsCleanup_is_false_when_the_folder_is_absent()
    {
        using var temp = new TempFolder();

        Service().NeedsCleanup(Path.Combine(temp.Path, "missing")).Should().BeFalse();
    }

    [Fact]
    public void NeedsCleanup_is_false_when_the_folder_holds_no_application()
    {
        using var temp = new TempFolder();
        temp.WriteFile("leftover.txt");

        Service().NeedsCleanup(temp.Path).Should().BeFalse();
    }

    [Fact]
    public void NeedsCleanup_is_true_while_the_application_is_present()
    {
        using var temp = new TempFolder();
        temp.WriteFile("DevCleaner.exe");

        Service().NeedsCleanup(temp.Path).Should().BeTrue();
    }

    [Fact]
    public void DeleteLeftovers_declined_deletes_nothing()
    {
        using var temp = new TempFolder();
        temp.WriteFile("DevCleaner.exe");

        var outcome = Service().DeleteLeftovers(temp.Path, approved: false);

        outcome.Should().BeOfType<LeftoverCleanupOutcome.Declined>();
        Directory.Exists(temp.Path).Should().BeTrue();
    }

    [Fact]
    public void DeleteLeftovers_approved_removes_the_install_folder_only()
    {
        using var temp = new TempFolder();
        var install = Path.Combine(temp.Path, "DevCleaner");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "DevCleaner.exe"), "x");
        var neighbour = Path.Combine(temp.Path, "OtherApp");
        Directory.CreateDirectory(neighbour);
        File.WriteAllText(Path.Combine(neighbour, "keep.txt"), "x");

        var outcome = Service().DeleteLeftovers(install, approved: true);

        outcome.Should().BeOfType<LeftoverCleanupOutcome.Deleted>();
        Directory.Exists(install).Should().BeFalse();
        Directory.Exists(neighbour).Should().BeTrue();
    }

    [Fact]
    public void DeleteLeftovers_reports_the_failure_with_the_message_the_prompt_shows()
    {
        using var temp = new TempFolder();
        var missing = Path.Combine(temp.Path, "already-gone");

        var outcome = Service().DeleteLeftovers(missing, approved: true);

        var failed = outcome.Should().BeOfType<LeftoverCleanupOutcome.Failed>().Subject;
        failed.Message.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void DeleteLeftovers_answers_for_a_bare_drive_instead_of_the_folder_it_names()
    {
        // "C:" alone is the current folder on that drive, and that folder really exists during a
        // test run - so the value must be resolved to the volume root, where the delete is refused.
        var root = Path.GetPathRoot(Path.GetTempPath())!;

        var outcome = Service().DeleteLeftovers(root[..^1], approved: true);

        outcome.Should().BeOfType<LeftoverCleanupOutcome.Failed>();
        Directory.Exists(root).Should().BeTrue();
    }
}
