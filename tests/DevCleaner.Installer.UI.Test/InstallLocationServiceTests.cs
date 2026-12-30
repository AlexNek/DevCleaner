using System.IO;
using DevCleaner.Installer.Services;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The location service against temp folders only. It is the single owner of the entry
/// executable's name (<c>W14</c>), so the derivation is asserted here and nowhere else.
/// </summary>
public sealed class InstallLocationServiceTests
{
    private readonly InstallLocationService _service = new();

    [Fact]
    public void ApplicationExePath_for_empty_folder_returns_empty_not_a_bare_name()
    {
        // The value the relaunch line records for an empty folder must stay empty (W30).
        _service.ApplicationExePath(string.Empty).Should().BeEmpty();
    }

    [Theory]
    [InlineData(@"C:\Fake\DevCleaner", @"C:\Fake\DevCleaner\DevCleaner.exe")]
    [InlineData(@"C:\Fake\DevCleaner\", @"C:\Fake\DevCleaner\DevCleaner.exe")]
    [InlineData(@"C:\Fake\DevCleaner\Tools", @"C:\Fake\DevCleaner\Tools\DevCleaner.exe")]
    public void ApplicationExePath_derives_the_entry_point_once(string folder, string expected)
    {
        _service.ApplicationExePath(folder).Should().Be(expected);
    }

    [Fact]
    public void GetDefaultInstallFolder_ends_with_the_product_folder()
    {
        var folder = _service.GetDefaultInstallFolder();

        Path.GetFileName(folder.TrimEnd('\\')).Should().Be("DevCleaner");
        Path.IsPathRooted(folder).Should().BeTrue();
    }

    [Fact]
    public void IsApplicationPresent_follows_the_file_on_disk()
    {
        using var temp = new TempFolder();

        _service.IsApplicationPresent(temp.Path).Should().BeFalse();

        temp.WriteFile("DevCleaner.exe");

        _service.IsApplicationPresent(temp.Path).Should().BeTrue();
        _service.IsApplicationPresent(temp.Path + "\\").Should().BeTrue();
    }

    [Fact]
    public void FolderExists_answers_for_a_present_and_an_absent_folder()
    {
        using var temp = new TempFolder();
        var missing = Path.Combine(temp.Path, "not-here");

        _service.FolderExists(temp.Path).Should().BeTrue();
        _service.FolderExists(missing).Should().BeFalse();
    }

    [Theory]
    [InlineData("", false)]                       // empty folder: nothing to warn about
    [InlineData("readme.txt", true)]              // a file makes it non-empty
    [InlineData(@"sub\file.txt", true)]           // a nested item counts too
    public void FolderExistsAndNonEmpty_answers_for_temp_folders(string relative, bool expected)
    {
        using var temp = new TempFolder();
        if (relative.Length > 0)
            temp.WriteFile(relative);

        _service.FolderExistsAndNonEmpty(temp.Path).Should().Be(expected);
    }

    [Fact]
    public void FolderExistsAndNonEmpty_is_false_for_an_absent_folder()
    {
        using var temp = new TempFolder();

        _service.FolderExistsAndNonEmpty(Path.Combine(temp.Path, "missing")).Should().BeFalse();
    }
}
