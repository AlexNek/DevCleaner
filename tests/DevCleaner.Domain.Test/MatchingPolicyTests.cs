using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class MatchingPolicyTests
{
    [Theory]
    [InlineData("*.csproj", "App.csproj", true)]
    [InlineData("*.csproj", "app.CSPROJ", true)]
    [InlineData("?ile", "file", true)]
    [InlineData("*", "anything", true)]
    [InlineData("*.cs", "a.csx", false)]
    [InlineData("bin", "BIN", true)]
    [InlineData("a*b*c", "axxbyyc", true)]
    [InlineData("", "a", false)]
    [InlineData("*.cs", null, false)]
    public void GlobPattern_matches_wildcards_case_insensitively(string pattern, string? value, bool expected)
    {
        GlobPattern.Matches(pattern, value).Should().Be(expected);
    }

    [Theory]
    [InlineData("**/bin", "bin", true)]
    [InlineData("**/bin", "src/app/bin", true)]
    [InlineData("src/*/bin", "src/app/bin", true)]
    [InlineData("src/*/bin", "src/app/sub/bin", false)]
    [InlineData("src/**/bin", "src/app/sub/bin", true)]
    [InlineData("src/**/bin", "src/bin", true)]
    [InlineData("build", "BUILD", true)]
    [InlineData("build", "app/build", false)]
    [InlineData("a/**/b", "a/b", true)]
    [InlineData("**", "anything/at/all", true)]
    [InlineData("", "bin", false)]
    public void RelativePathPattern_matches_segments_and_double_star(string pattern, string relative, bool expected)
    {
        RelativePathPattern.Matches(pattern, relative).Should().Be(expected);
    }

    [Fact]
    public void SuggestionPolicy_template_suggests_recycle_for_confirmed_build_artifacts()
    {
        var artifact = Template("dotnet", CleanupDecision.Recycle, isBuildArtifact: true);
        SuggestionPolicy.ForTemplate(artifact, confirmed: true, isStale: true).Should().Be(CleanupDecision.Recycle);
        SuggestionPolicy.ForTemplate(artifact, confirmed: true, isStale: false).Should().Be(CleanupDecision.Recycle);
        SuggestionPolicy.ForTemplate(artifact, confirmed: false, isStale: true).Should().Be(CleanupDecision.Keep);
    }

    [Fact]
    public void SuggestionPolicy_template_suggests_archive_for_stale_non_build_artifacts()
    {
        var material = Template("generic-output", CleanupDecision.Recycle, isBuildArtifact: false);
        SuggestionPolicy.ForTemplate(material, confirmed: true, isStale: true).Should().Be(CleanupDecision.Archive);
        SuggestionPolicy.ForTemplate(material, confirmed: true, isStale: false).Should().Be(CleanupDecision.Recycle);
    }

    [Fact]
    public void SuggestionPolicy_keep_template_never_suggests_action()
    {
        var keepTemplate = Template("cpp", CleanupDecision.Keep, isBuildArtifact: false);
        SuggestionPolicy.ForTemplate(keepTemplate, confirmed: true, isStale: true).Should().Be(CleanupDecision.Keep);
    }

    [Fact]
    public void SuggestionPolicy_rule_suggests_keep_recycle_or_archive()
    {
        SuggestionPolicy.ForRule(confirmed: false, isStale: true).Should().Be(CleanupDecision.Keep);
        SuggestionPolicy.ForRule(confirmed: true, isStale: false).Should().Be(CleanupDecision.Recycle);
        SuggestionPolicy.ForRule(confirmed: true, isStale: true).Should().Be(CleanupDecision.Archive);
    }

    [Fact]
    public void SuggestionPolicy_staleness_uses_threshold_and_disables_at_zero()
    {
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        SuggestionPolicy.IsStale(null, now, 30).Should().BeFalse();
        SuggestionPolicy.IsStale(now.AddDays(-30), now, 0).Should().BeFalse();
        SuggestionPolicy.IsStale(now.AddDays(-30), now, -1).Should().BeFalse();
        SuggestionPolicy.IsStale(now.AddDays(-30), now, 30).Should().BeTrue();
        SuggestionPolicy.IsStale(now.AddDays(-29), now, 30).Should().BeFalse();
    }

    private static CleanupTemplate Template(string id, CleanupDecision suggested, bool isBuildArtifact)
    {
        return new CleanupTemplate
        {
            Id = id,
            Name = id,
            CandidateDirectoryNames = ["dist"],
            SuggestedDecision = suggested,
            IsBuildArtifact = isBuildArtifact,
        };
    }
}
