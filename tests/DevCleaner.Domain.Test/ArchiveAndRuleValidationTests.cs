using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class ArchiveAndRuleValidationTests
{
    [Fact]
    public void ArchiveLayout_builds_destination_under_sanitized_root_leaf()
    {
        ArchiveLayout.GetDestination(@"D:\archive", @"C:\test\root", @"C:\test\root\src\app\bin")
            .Should().Be(@"D:\archive\root\src\app\bin");
        ArchiveLayout.GetDestination(@"D:\archive", @"C:\test\root", @"C:\test\root\bin")
            .Should().Be(@"D:\archive\root\bin");
        ArchiveLayout.GetDestination(@"D:\archive", @"C:\test\root?", @"C:\test\root?\bin")
            .Should().Be(@"D:\archive\root_\bin");
    }

    [Fact]
    public void ArchiveLayout_returns_null_when_destination_cannot_be_resolved()
    {
        ArchiveLayout.GetDestination(null, @"C:\test\root", @"C:\test\root\bin").Should().BeNull();
        ArchiveLayout.GetDestination("", @"C:\test\root", @"C:\test\root\bin").Should().BeNull();
        ArchiveLayout.GetDestination(@"D:\archive", @"C:\test\root", @"C:\test\root").Should().BeNull();
        ArchiveLayout.GetDestination(@"D:\archive", @"C:\test\root", @"C:\test\other\bin").Should().BeNull();
    }

    [Fact]
    public void ArchiveLayout_validates_archive_location()
    {
        RootConfiguration[] roots = [new() { Path = @"C:\test\root" }];
        ArchiveLayout.ValidateArchiveLocation(null, roots, []).Should().BeNull();
        ArchiveLayout.ValidateArchiveLocation("archive", roots, [])
            .Should().Be("Archive directory must be an absolute path.");
        ArchiveLayout.ValidateArchiveLocation(@"C:\", roots, [])
            .Should().Be("Archive directory must not be a filesystem root.");
        ArchiveLayout.ValidateArchiveLocation(@"C:\test\root", roots, [])
            .Should().Be(@"Archive directory cannot be the scanned root itself or a parent of it ('C:\test\root').");
        ArchiveLayout.ValidateArchiveLocation(@"C:\test", roots, [])
            .Should().Be(@"Archive directory cannot be the scanned root itself or a parent of it ('C:\test\root').");
        ArchiveLayout.ValidateArchiveLocation(@"C:\test\root\archive", roots, [])
            .Should().Be(
                @"Archive directory is inside scanned root 'C:\test\root' but is not excluded; add it to exclusions or choose another location.");
        ArchiveLayout.ValidateArchiveLocation(@"C:\test\root\archive", roots, [@"C:\test\root\archive"]).Should().BeNull();
        ArchiveLayout.ValidateArchiveLocation(@"C:\test\root\archive", roots, ["archive"]).Should().BeNull();
        ArchiveLayout.ValidateArchiveLocation(@"D:\archive", roots, []).Should().BeNull();
    }

    [Fact]
    public void ArchiveLayout_compares_volumes()
    {
        var environment = new VolumeEnvironment();
        ArchiveLayout.IsSameVolume(environment, @"C:\archive", @"C:\test\root").Should().BeTrue();
        ArchiveLayout.IsSameVolume(environment, @"D:\archive", @"C:\test\root").Should().BeFalse();
        ArchiveLayout.IsSameVolume(environment, "", @"C:\test\root").Should().BeFalse();
        // Device-namespace UNC paths name the real server and share two segments deeper, so
        // the "\\.\UNC" prefix alone must never make two different shares look like one volume.
        ArchiveLayout.IsSameVolume(environment, @"\\.\UNC\server\backups\archive", @"\\.\UNC\server\work\root")
            .Should().BeFalse();
        ArchiveLayout.IsSameVolume(environment, @"\\.\UNC\alpha\work\root", @"\\.\UNC\beta\work\root")
            .Should().BeFalse();
        ArchiveLayout.IsSameVolume(environment, @"\\.\UNC\server\work\other", @"\\.\UNC\server\work\root")
            .Should().BeTrue();
        ArchiveLayout.IsSameVolume(environment, @"\\.\C:\backup", @"\\.\UNC\server\work\root").Should().BeFalse();
        ArchiveLayout.IsSameVolume(environment, @"C:\archive", @"\\.\UNC\server\work\root").Should().BeFalse();
    }

    [Fact]
    public void RuleValidator_accepts_valid_template()
    {
        var template = new CleanupTemplate
        {
            Id = "user-template",
            Name = "My template",
            CandidateDirectoryNames = ["dist"],
        };
        RuleValidator.Validate(template).Should().BeEmpty();
    }

    [Fact]
    public void RuleValidator_reports_template_errors()
    {
        var template = new CleanupTemplate
        {
            Id = "user-template",
            Name = "",
            CandidateDirectoryNames = [],
            MarkerPatterns = ["dir/marker", ""],
            ExcludedNames = ["a\\b", ""],
        };
        RuleValidator.Validate(template).Should().Equal(
            "Name is required.",
            "A template needs at least one candidate directory name.",
            "Marker pattern 'dir/marker' must match a file name, not a path.",
            "Marker pattern cannot be empty.",
            "Excluded name 'a\\b' must be a single directory name without path separators.",
            "Excluded name cannot be empty.");
    }

    [Fact]
    public void RuleValidator_reports_candidate_directory_name_errors()
    {
        var empty = new CleanupTemplate { Id = "t", Name = "T", CandidateDirectoryNames = [""] };
        RuleValidator.Validate(empty).Should().Equal("Candidate directory name cannot be empty.");

        var nested = new CleanupTemplate { Id = "t", Name = "T", CandidateDirectoryNames = ["a/b"] };
        RuleValidator.Validate(nested).Should().Equal(
            "Candidate directory name 'a/b' must be a single directory name without path separators.");
    }

    [Theory]
    [InlineData("cache", null, true)]
    [InlineData(null, "**/cache", true)]
    public void RuleValidator_accepts_valid_custom_rule(string? directoryName, string? pattern, bool valid)
    {
        var rule = new CustomRule
        {
            Id = "rule-1",
            Name = "Cache",
            DirectoryName = directoryName,
            RelativePathPattern = pattern,
            ExcludedPaths = [@"C:\test\root\keep"],
        };
        RuleValidator.Validate(rule).Should().BeEmpty();
        valid.Should().BeTrue();
    }

    [Fact]
    public void RuleValidator_requires_exactly_one_match_definition()
    {
        var neither = new CustomRule { Id = "rule-1", Name = "Cache" };
        RuleValidator.Validate(neither).Should().Equal(
            "A rule must define exactly one of: an exact directory name or a relative-path pattern.");

        var both = new CustomRule
        {
            Id = "rule-1",
            Name = "Cache",
            DirectoryName = "cache",
            RelativePathPattern = "**/cache",
        };
        RuleValidator.Validate(both).Should().Equal(
            "A rule must define exactly one of: an exact directory name or a relative-path pattern.");
    }

    [Fact]
    public void RuleValidator_reports_custom_rule_field_errors()
    {
        var rule = new CustomRule
        {
            Id = "rule-1",
            Name = " ",
            DirectoryName = "a/b",
            RequiredProjectMarkers = ["a/marker.csproj"],
            ExcludedNames = ["x/y"],
            ExcludedPaths = ["", "../x", "a:."],
        };
        RuleValidator.Validate(rule).Should().Equal(
            "Name is required.",
            "Directory name 'a/b' must be a single directory name without path separators.",
            "Required project marker 'a/marker.csproj' must match a file name, not a path.",
            "Excluded name 'x/y' must be a single directory name without path separators.",
            "Excluded paths cannot be empty.",
            "Excluded relative-path pattern '../x' must not contain '.' or '..' segments.",
            "Excluded relative-path pattern 'a:.' contains characters that are not valid in a path.");
    }

    [Fact]
    public void RuleValidator_reports_relative_pattern_errors()
    {
        var dot = new CustomRule { Id = "r", Name = "R", RelativePathPattern = "../x" };
        RuleValidator.Validate(dot).Should().Equal(
            "Relative-path pattern '../x' must not contain '.' or '..' segments.");

        var invalidChars = new CustomRule { Id = "r", Name = "R", RelativePathPattern = "a:b" };
        RuleValidator.Validate(invalidChars).Should().Equal(
            "Relative-path pattern 'a:b' contains characters that are not valid in a path.");
    }

    [Fact]
    public void Finding_computed_flags_reflect_state()
    {
        var baseFinding = new Finding
        {
            Path = @"C:\test\root\bin",
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsConfirmed = true,
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
        };

        baseFinding.IsNested.Should().BeFalse();
        baseFinding.IsProtected.Should().BeFalse();
        baseFinding.IsBlocked.Should().BeFalse();
        baseFinding.IsEligibleForBulkSelection.Should().BeTrue();
        (baseFinding with { SuggestedDecision = CleanupDecision.Archive }).IsEligibleForBulkSelection.Should().BeTrue();
        (baseFinding with { SuggestedDecision = CleanupDecision.Keep }).IsEligibleForBulkSelection.Should().BeFalse();
        (baseFinding with { SuggestedDecision = CleanupDecision.DeletePermanently }).IsEligibleForBulkSelection.Should().BeFalse();
        (baseFinding with { IsFullyAnalyzed = false }).IsEligibleForBulkSelection.Should().BeFalse();
        (baseFinding with { IsConfirmed = false }).IsEligibleForBulkSelection.Should().BeFalse();
        (baseFinding with { Status = FindingStatus.Blocked }).IsEligibleForBulkSelection.Should().BeFalse();
        (baseFinding with { Status = FindingStatus.Excluded }).IsEligibleForBulkSelection.Should().BeFalse();
        (baseFinding with { ParentCandidatePath = @"C:\test\root\outer" }).IsNested.Should().BeTrue();
        (baseFinding with { ContainsProtectedContent = true }).IsProtected.Should().BeTrue();
        (baseFinding with { ContainsReparsePoint = true }).IsProtected.Should().BeTrue();
        (baseFinding with { Status = FindingStatus.Inaccessible }).IsBlocked.Should().BeTrue();
        (baseFinding with { Status = FindingStatus.Blocked }).IsBlocked.Should().BeTrue();
        (baseFinding with { Status = FindingStatus.Discovered }).IsBlocked.Should().BeFalse();
    }

    private sealed class VolumeEnvironment : ISystemEnvironment
    {
        public string GetUserProfilePath() => @"C:\test\profile";

        public string GetVolumeRoot(string path) => PathText.GetVolumeRootText(path);
    }
}
