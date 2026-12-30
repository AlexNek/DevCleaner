using System.IO;
using DevCleaner.Installer.Services;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The machine-facing service's pure parts and its one reachable process outcome. No test
/// starts a process: the uninstaller is fed a file that does not exist, so the start throws
/// before anything spawns (<c>E9</c>), and the ARP read uses an obviously-fake bundle id,
/// which resolves to no key on any machine (hermetic, <c>W32</c>).
/// </summary>
public sealed class MaintenanceServiceTests
{
    /// <summary>A bundle id no machine can have installed under.</summary>
    private const string FakeBundleId = "{00000000-0000-0000-0000-0000000000fe}";

    private readonly MaintenanceService _service = new();

    [Theory]
    [InlineData("\"C:\\Fake\\Uninstall.exe\" /quiet /norestart", @"C:\Fake\Uninstall.exe", "/quiet /norestart")]
    [InlineData("\"C:\\Fake Path\\Uninstall.exe\" /q", @"C:\Fake Path\Uninstall.exe", "/q")]
    [InlineData("\"C:\\Fake\\Uninstall.exe\"", @"C:\Fake\Uninstall.exe", "")]
    [InlineData("C:\\Fake\\Uninstall.exe /q", @"C:\Fake\Uninstall.exe", "/q")]
    [InlineData("C:\\Fake\\Uninstall.exe", @"C:\Fake\Uninstall.exe", "")]
    [InlineData("   \"C:\\Fake\\Uninstall.exe\"   /q   ", @"C:\Fake\Uninstall.exe", "/q")]
    // An unterminated quote is not a quoted path: the first space still splits it.
    [InlineData("\"unterminated /q", "\"unterminated", "/q")]
    public void SplitCommandLine_separates_the_file_from_its_arguments(
        string command, string file, string arguments)
    {
        var split = _service.SplitCommandLine(command);

        split.File.Should().Be(file);
        split.Arguments.Should().Be(arguments);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void GetRelatedBundleUninstallCommand_answers_null_without_an_identity(string? bundleId)
    {
        _service.GetRelatedBundleUninstallCommand(bundleId).Should().BeNull();
    }

    [Fact]
    public void GetRelatedBundleUninstallCommand_answers_null_for_a_bundle_this_machine_never_had()
    {
        _service.GetRelatedBundleUninstallCommand(FakeBundleId).Should().BeNull();
    }

    [Fact]
    public async Task RunUninstallerAsync_reports_the_start_that_threw_as_Failed()
    {
        using var temp = new TempFolder();
        var missing = Path.Combine(temp.Path, "no-such-uninstaller.exe");

        var result = await _service.RunUninstallerAsync(missing, "/quiet");

        var failed = result.Should().BeOfType<InstallerUninstallResult.Failed>().Subject;
        failed.Message.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void ReadExeVersion_answers_Unknown_for_a_path_that_does_not_exist()
    {
        using var temp = new TempFolder();

        _service.ReadExeVersion(Path.Combine(temp.Path, "missing.exe")).Should().Be("Unknown");
    }

    [Fact]
    public void ReadExeVersion_never_reports_git_metadata_after_the_plus()
    {
        // The test assembly is the only file read: its version string is a build product,
        // and the rule under test is that anything after '+' is dropped.
        var version = _service.ReadExeVersion(typeof(MaintenanceServiceTests).Assembly.Location);

        version.Should().NotBeNullOrEmpty();
        version.Should().NotContain("+");
    }
}
