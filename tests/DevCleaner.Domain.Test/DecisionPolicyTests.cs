using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class DecisionPolicyTests
{
    [Theory]
    [InlineData(CleanupDecision.Recycle, true)]
    [InlineData(CleanupDecision.Archive, true)]
    [InlineData(CleanupDecision.DeletePermanently, true)]
    [InlineData(CleanupDecision.Keep, false)]
    [InlineData(CleanupDecision.Exclude, false)]
    public void IsActDecision_identifies_filesystem_actions(CleanupDecision decision, bool expected)
    {
        DecisionPolicy.IsActDecision(decision).Should().Be(expected);
    }

    [Fact]
    public void Validate_allows_keep_and_exclude_for_any_finding()
    {
        var blocked = SampleFinding(f => f with { ContainsProtectedContent = true, Status = FindingStatus.Blocked });
        DecisionPolicy.Validate(blocked, CleanupDecision.Keep, allowPermanentDeletion: false).IsAllowed.Should().BeTrue();
        DecisionPolicy.Validate(blocked, CleanupDecision.Exclude, allowPermanentDeletion: false).IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void Validate_denies_protected_content_before_reparse_points()
    {
        var finding = SampleFinding(f => f with
        {
            ContainsProtectedContent = true,
            ProtectedContentDetail = "project/solution file 'App.csproj' at 'C:\\test\\root\\bin\\App.csproj'",
            ContainsReparsePoint = true,
            ReparsePointDetail = "reparse point 'C:\\test\\root\\bin\\link'",
        });
        var validation = DecisionPolicy.Validate(finding, CleanupDecision.Recycle, allowPermanentDeletion: false);
        validation.IsAllowed.Should().BeFalse();
        validation.Reason.Should().Be(
            "Blocked: candidate contains protected content (project/solution file 'App.csproj' at 'C:\\test\\root\\bin\\App.csproj'); it is never partially cleaned.");
    }

    [Fact]
    public void Validate_denies_reparse_points()
    {
        var finding = SampleFinding(f => f with
        {
            ContainsReparsePoint = true,
            ReparsePointDetail = "reparse point 'C:\\test\\root\\bin\\link'",
        });
        var validation = DecisionPolicy.Validate(finding, CleanupDecision.Recycle, allowPermanentDeletion: false);
        validation.IsAllowed.Should().BeFalse();
        validation.Reason.Should().Be(
            "Blocked: candidate contains a reparse point (reparse point 'C:\\test\\root\\bin\\link'); uncertain targets are skipped.");
    }

    [Fact]
    public void Validate_denies_inaccessible_and_unfinished_findings()
    {
        var inaccessible = SampleFinding(f => f with { Status = FindingStatus.Inaccessible });
        DecisionPolicy.Validate(inaccessible, CleanupDecision.Recycle, true).Reason
            .Should().Be("Candidate could not be read during scanning and cannot be acted on.");

        var unfinished = SampleFinding(f => f with { IsFullyAnalyzed = false });
        DecisionPolicy.Validate(unfinished, CleanupDecision.Recycle, true).Reason
            .Should().Be("Candidate has not finished analysis yet; wait for size estimation to complete.");
    }

    [Fact]
    public void Validate_denies_act_decisions_for_non_discovered_status()
    {
        var recycled = SampleFinding(f => f with { Status = FindingStatus.Recycled });
        DecisionPolicy.Validate(recycled, CleanupDecision.Recycle, true).Reason
            .Should().Be("Finding status 'Recycled' does not allow an act decision.");
    }

    [Fact]
    public void Validate_allows_act_decision_for_excluded_status()
    {
        var excluded = SampleFinding(f => f with { Status = FindingStatus.Excluded });
        DecisionPolicy.Validate(excluded, CleanupDecision.Recycle, false).IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void Validate_requires_opt_in_for_permanent_deletion()
    {
        var finding = SampleFinding(f => f);
        DecisionPolicy.Validate(finding, CleanupDecision.DeletePermanently, allowPermanentDeletion: false).Reason
            .Should().Be("Permanent deletion is disabled for this profile.");
        DecisionPolicy.Validate(finding, CleanupDecision.DeletePermanently, allowPermanentDeletion: true).IsAllowed
            .Should().BeTrue();
        DecisionPolicy.Validate(finding, CleanupDecision.Recycle, allowPermanentDeletion: false).IsAllowed
            .Should().BeTrue();
        DecisionPolicy.Validate(finding, CleanupDecision.Archive, allowPermanentDeletion: false).IsAllowed
            .Should().BeTrue();
    }

    private static Finding SampleFinding(Func<Finding, Finding> transform)
    {
        var finding = new Finding
        {
            Path = @"C:\test\root\bin",
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsConfirmed = true,
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Keep,
        };
        return transform(finding);
    }
}
