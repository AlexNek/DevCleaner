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
    [InlineData(@"C:\Fake\DevCleaner\\\\", @"C:\Fake\DevCleaner\DevCleaner.exe")]
    [InlineData(@"D:\", @"D:\DevCleaner.exe")]
    [InlineData("D:", @"D:\DevCleaner.exe")]
    [InlineData(@"D:\Apps\DevCleaner\", @"D:\Apps\DevCleaner\DevCleaner.exe")]
    public void ApplicationExePath_derives_the_entry_point_once(string folder, string expected)
    {
        _service.ApplicationExePath(folder).Should().Be(expected);
        // A value that is not rooted is read against the current directory of its drive.
        Path.IsPathRooted(_service.ApplicationExePath(folder)).Should().BeTrue();
    }

    [Theory]
    [InlineData(@"C:\Fake\DevCleaner\", @"C:\Fake\DevCleaner")]   // the recorded folder loses its separator
    [InlineData(@"C:\Fake\DevCleaner", @"C:\Fake\DevCleaner")]    // already trimmed: unchanged
    [InlineData(@"D:\", @"D:\")]                                  // a drive root keeps its separator
    [InlineData("D:", @"D:\")]
    [InlineData(@"\\server\share\", @"\\server\share")]           // a share root is still a folder
    [InlineData("", "")]
    [InlineData("\\", "\\")]                                      // separators only: never a relative name
    public void NormalizeFolder_never_leaves_a_path_relative_to_a_drive(string folder, string expected)
    {
        _service.NormalizeFolder(folder).Should().Be(expected);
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
        _service.IsApplicationPresent(temp.Path + "\\\\").Should().BeTrue();
    }

    [Theory]
    [InlineData(@"D:\", true)]
    [InlineData("D:", true)]                                  // the same drive, written without its root
    [InlineData(@"D:\\", true)]
    [InlineData("\\", true)]                                   // root of the current drive
    [InlineData(@"\\server\share", true)]                     // a share root is a whole volume too
    [InlineData(@"C:\Fake\DevCleaner", false)]
    [InlineData(@"C:\Fake\DevCleaner\", false)]
    [InlineData(@"\\server\share\DevCleaner", false)]
    [InlineData("", false)]                                    // unset: the MSI keeps its compiled default
    public void IsRootFolder_answers_for_a_whole_volume_or_share(string folder, bool expected)
    {
        _service.IsRootFolder(folder).Should().Be(expected);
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
