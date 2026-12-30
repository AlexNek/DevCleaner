using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class PathTextTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void Normalize_returns_empty_for_missing_input(string? input, string expected)
    {
        PathText.Normalize(input).Should().Be(expected);
    }

    [Theory]
    [InlineData(@"c:/test//a/./b/../c/", @"c:\test\a\c")]
    [InlineData(@"\\?\C:\test\a", @"C:\test\a")]
    [InlineData(@"\\server\share\a\..\b", @"\\server\share\b")]
    [InlineData(@"\\server\share\", @"\\server\share")]
    [InlineData(@"C:\test\root\", @"C:\test\root")]
    [InlineData("C:", @"C:\")]
    [InlineData(@"C:\", @"C:\")]
    public void Normalize_resolves_separators_segments_and_trailing_separator(string input, string expected)
    {
        PathText.Normalize(input).Should().Be(expected);
    }

    [Theory]
    [InlineData(@"C:\test", true)]
    [InlineData(@"\\server\share\a", true)]
    [InlineData(@"test\a", false)]
    [InlineData("", false)]
    public void IsAbsolute_detects_drive_and_unc_paths(string path, bool expected)
    {
        PathText.IsAbsolute(path).Should().Be(expected);
    }

    [Theory]
    [InlineData(@"C:\", true)]
    [InlineData("c:/", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData(@"\\server\share\a", false)]
    [InlineData(@"C:\test", false)]
    public void IsFilesystemRoot_detects_drive_and_share_roots(string path, bool expected)
    {
        PathText.IsFilesystemRoot(path).Should().Be(expected);
    }

    [Fact]
    public void EqualsPath_is_case_insensitive_after_normalization()
    {
        PathText.EqualsPath(@"C:\Test\A", "c:/test/a/").Should().BeTrue();
        PathText.EqualsPath(@"C:\Test\A", @"C:\Test\B").Should().BeFalse();
    }

    [Fact]
    public void IsWithin_is_strict_and_segment_aware()
    {
        PathText.IsWithin(@"C:\test\root", @"C:\test\root\bin").Should().BeTrue();
        PathText.IsWithin(@"C:\test\root", @"C:\TEST\ROOT\BIN").Should().BeTrue();
        PathText.IsWithin(@"C:\test\root", @"C:\test\root").Should().BeFalse();
        PathText.IsWithin(@"C:\test\root", @"C:\test\root2").Should().BeFalse();
        PathText.IsWithin(@"C:\test\root", @"C:\test").Should().BeFalse();
        PathText.IsWithin(@"C:\", @"C:\test").Should().BeTrue();
    }

    [Fact]
    public void IsSameOrWithin_accepts_equal_and_contained_paths()
    {
        PathText.IsSameOrWithin(@"C:\test\root", @"C:\test\root").Should().BeTrue();
        PathText.IsSameOrWithin(@"C:\test\root", @"C:\test\root\bin").Should().BeTrue();
        PathText.IsSameOrWithin(@"C:\test\root", @"C:\test\other").Should().BeFalse();
    }

    [Fact]
    public void GetRelativePath_returns_relative_empty_or_null()
    {
        PathText.GetRelativePath(@"C:\test\root", @"C:\test\root\a\b").Should().Be(@"a\b");
        PathText.GetRelativePath(@"C:\test\root", @"C:\test\root").Should().BeEmpty();
        PathText.GetRelativePath(@"C:\test\root", @"C:\test\other\a").Should().BeNull();
    }

    [Theory]
    [InlineData(@"C:\", "C:")]
    [InlineData(@"\\server\share\sub", "sub")]
    [InlineData(@"\\server\share", "share")]
    [InlineData(@"C:\test\root", "root")]
    [InlineData("", "")]
    public void GetLeaf_returns_last_segment(string path, string expected)
    {
        PathText.GetLeaf(path).Should().Be(expected);
    }

    [Fact]
    public void GetParent_returns_parent_or_null_for_roots()
    {
        PathText.GetParent(@"C:\").Should().BeNull();
        PathText.GetParent(@"\\server\share").Should().BeNull();
        PathText.GetParent(@"C:\test").Should().Be(@"C:\");
        PathText.GetParent(@"C:\test\root").Should().Be(@"C:\test");
    }

    [Fact]
    public void Combine_normalizes_combined_path()
    {
        PathText.Combine(@"C:\test", "a/b").Should().Be(@"C:\test\a\b");
        PathText.Combine(@"C:\test", "").Should().Be(@"C:\test");
    }

    [Theory]
    [InlineData("App.csproj", ".csproj")]
    [InlineData(".gitignore", "")]
    [InlineData("file.", "")]
    [InlineData("file", "")]
    public void GetExtension_ignores_leading_and_trailing_dots(string name, string expected)
    {
        PathText.GetExtension(name).Should().Be(expected);
    }

    [Theory]
    [InlineData(@"c:\test", "c:\\")]
    [InlineData(@"\\server\share\sub", @"\\server\share")]
    [InlineData(@"\\.\UNC\server\share\sub", @"\\.\UNC\server\share")]
    [InlineData(@"\\.\unc\server\share", @"\\.\unc\server\share")]
    [InlineData(@"\\.\C:\test", @"\\.\C:\")]
    [InlineData(@"\\.\PhysicalDrive0", "")]
    [InlineData("relative", "")]
    public void GetVolumeRootText_returns_volume_root_or_empty(string path, string expected)
    {
        PathText.GetVolumeRootText(path).Should().Be(expected);
    }

    [Theory]
    [InlineData("C:", "C_")]
    [InlineData("a<b>c", "a_b_c")]
    [InlineData("name. ", "name")]
    [InlineData(".", "_")]
    [InlineData("..", "_")]
    [InlineData("", "_")]
    [InlineData("   ", "_")]
    [InlineData("ok", "ok")]
    public void SanitizeSegment_replaces_invalid_characters(string segment, string expected)
    {
        PathText.SanitizeSegment(segment).Should().Be(expected);
    }
}
