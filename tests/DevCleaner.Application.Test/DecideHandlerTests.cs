using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class DecideHandlerTests
{
    [Fact]
    public void Validate_uses_profile_permanent_deletion_opt_in()
    {
        var handler = new DecideHandler(new InMemoryProfileStore());
        var finding = Finding(@"C:\test\root\bin");

        handler.Validate(finding, CleanupDecision.DeletePermanently, Profile())
            .Should().Be(DecisionValidation.Deny("Permanent deletion is disabled for this profile."));
        handler.Validate(finding, CleanupDecision.DeletePermanently, Profile() with { AllowPermanentDeletion = true })
            .IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void Apply_recycle_sets_decision_without_saving_profile()
    {
        var store = new InMemoryProfileStore();
        var handler = new DecideHandler(store);
        var finding = Finding(@"C:\test\root\bin");
        var profile = Profile();

        var result = handler.Apply(finding, CleanupDecision.Recycle, profile);

        result.Applied.Should().BeTrue();
        result.Error.Should().BeNull();
        result.Finding.Decision.Should().Be(CleanupDecision.Recycle);
        result.Finding.Status.Should().Be(FindingStatus.Discovered);
        result.Profile.Should().BeSameAs(profile);
        store.SaveCalls.Should().Be(0);
    }

    [Fact]
    public void Apply_keep_restores_excluded_finding_to_discovered()
    {
        var handler = new DecideHandler(new InMemoryProfileStore());
        var excluded = Finding(@"C:\test\root\bin") with
        {
            Decision = CleanupDecision.Exclude,
            Status = FindingStatus.Excluded,
        };

        var result = handler.Apply(excluded, CleanupDecision.Keep, Profile());

        result.Applied.Should().BeTrue();
        result.Finding.Decision.Should().Be(CleanupDecision.Keep);
        result.Finding.Status.Should().Be(FindingStatus.Discovered);
    }

    [Fact]
    public void Apply_exclude_persists_exclusion_and_marks_finding_excluded()
    {
        var store = new InMemoryProfileStore();
        var handler = new DecideHandler(store);
        var profile = Profile() with { Exclusions = [@"C:\test\root\keep"] };
        var finding = Finding(@"C:\test\root\bin");

        var result = handler.Apply(finding, CleanupDecision.Exclude, profile);

        result.Applied.Should().BeTrue();
        result.Finding.Decision.Should().Be(CleanupDecision.Exclude);
        result.Finding.Status.Should().Be(FindingStatus.Excluded);
        result.Profile.Exclusions.Should().Equal(@"C:\test\root\keep", @"C:\test\root\bin");
        store.SaveCalls.Should().Be(1);
        store.Profiles.Should().ContainSingle().Which.Should().Be(result.Profile);
    }

    [Fact]
    public void Apply_exclude_does_not_duplicate_existing_exclusion_case_insensitively()
    {
        var store = new InMemoryProfileStore();
        var handler = new DecideHandler(store);
        var profile = Profile() with { Exclusions = [@"C:\test\root\keep"] };
        var finding = Finding(@"C:\TEST\ROOT\KEEP");

        var result = handler.Apply(finding, CleanupDecision.Exclude, profile);

        result.Applied.Should().BeTrue();
        result.Profile.Exclusions.Should().Equal(@"C:\test\root\keep");
        store.SaveCalls.Should().Be(1);
    }

    [Fact]
    public void Apply_returns_reason_and_original_finding_when_denied()
    {
        var store = new InMemoryProfileStore();
        var handler = new DecideHandler(store);
        var finding = Finding(@"C:\test\root\bin") with
        {
            ContainsProtectedContent = true,
            ProtectedContentDetail = "source file 'Program.cs' at 'C:\\test\\root\\bin\\Program.cs'",
            Status = FindingStatus.Blocked,
        };
        var profile = Profile();

        var result = handler.Apply(finding, CleanupDecision.Recycle, profile);

        result.Applied.Should().BeFalse();
        result.Error.Should().Be(
            "Blocked: candidate contains protected content (source file 'Program.cs' at 'C:\\test\\root\\bin\\Program.cs'); it is never partially cleaned.");
        result.Finding.Should().BeSameAs(finding);
        result.Profile.Should().BeSameAs(profile);
        store.SaveCalls.Should().Be(0);
    }

    [Fact]
    public void ApplyBulk_reports_denied_items_and_keeps_their_previous_decision()
    {
        var store = new InMemoryProfileStore();
        var handler = new DecideHandler(store);
        var first = Finding(@"C:\test\root\bin") with { Decision = CleanupDecision.Archive };
        var blocked = Finding(@"C:\test\root\blocked") with
        {
            ContainsProtectedContent = true,
            ProtectedContentDetail = "source file 'Program.cs' at 'C:\\test\\root\\blocked\\Program.cs'",
            Status = FindingStatus.Blocked,
        };
        var second = Finding(@"C:\test\root\obj") with { Decision = CleanupDecision.Archive };

        var result = handler.ApplyBulk([first, blocked, second], CleanupDecision.Recycle, Profile());

        result.Findings.Should().HaveCount(3);
        result.Findings[0].Decision.Should().Be(CleanupDecision.Recycle);
        result.Findings[1].Should().BeSameAs(blocked);
        result.Findings[2].Decision.Should().Be(CleanupDecision.Recycle);
        result.Denied.Should().Equal(
            @"C:\test\root\blocked: Blocked: candidate contains protected content (source file 'Program.cs' at 'C:\test\root\blocked\Program.cs'); it is never partially cleaned.");
        store.SaveCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(CleanupDecision.Recycle)]
    [InlineData(CleanupDecision.DeletePermanently)]
    public void ApplyBulk_never_changes_keep_marked_findings_to_a_deletion_decision(CleanupDecision decision)
    {
        var store = new InMemoryProfileStore();
        var handler = new DecideHandler(store);
        var first = Finding(@"C:\test\root\bin");
        var second = Finding(@"C:\test\root\obj");
        var profile = Profile() with { AllowPermanentDeletion = true };

        var result = handler.ApplyBulk([first, second], decision, profile);

        result.Findings.Should().Equal(first, second);
        result.Findings.Should().OnlyContain(finding => finding.Decision == CleanupDecision.Keep);
        result.Denied.Should().Equal(
            @"C:\test\root\bin: Marked Keep — a Keep-marked finding cannot be changed to Recycle Bin or Delete permanently in bulk; change it individually.",
            @"C:\test\root\obj: Marked Keep — a Keep-marked finding cannot be changed to Recycle Bin or Delete permanently in bulk; change it individually.");
        store.SaveCalls.Should().Be(0);
    }

    [Fact]
    public void ApplyBulk_still_allows_archive_and_exclude_from_keep_marked_findings()
    {
        var handler = new DecideHandler(new InMemoryProfileStore());

        var archived = handler.ApplyBulk([Finding(@"C:\test\root\bin")], CleanupDecision.Archive, Profile());
        var excluded = handler.ApplyBulk([Finding(@"C:\test\root\obj")], CleanupDecision.Exclude, Profile());

        archived.Denied.Should().BeEmpty();
        archived.Findings.Should().ContainSingle().Which.Decision.Should().Be(CleanupDecision.Archive);
        excluded.Denied.Should().BeEmpty();
        excluded.Findings.Should().ContainSingle().Which.Decision.Should().Be(CleanupDecision.Exclude);
    }

    [Fact]
    public void ApplyBulk_exclude_merges_exclusions_and_saves_once()
    {
        var store = new InMemoryProfileStore();
        var handler = new DecideHandler(store);
        var profile = Profile() with { Exclusions = [@"C:\test\root\old"] };

        var result = handler.ApplyBulk(
            [Finding(@"C:\test\root\bin"), Finding(@"C:\test\root\obj"), Finding(@"C:\TEST\ROOT\OLD")],
            CleanupDecision.Exclude,
            profile);

        result.Profile.Exclusions.Should().Equal(@"C:\test\root\old", @"C:\test\root\bin", @"C:\test\root\obj");
        result.Findings.Should().OnlyContain(finding =>
            finding.Decision == CleanupDecision.Exclude && finding.Status == FindingStatus.Excluded);
        result.Denied.Should().BeEmpty();
        store.SaveCalls.Should().Be(1);
    }

    [Fact]
    public void SelectAllEligible_selects_only_eligible_findings()
    {
        var handler = new DecideHandler(new InMemoryProfileStore());
        var eligibleRecycle = Finding(@"C:\test\root\bin");
        var eligibleArchive = Finding(@"C:\test\root\dist") with { SuggestedDecision = CleanupDecision.Archive };
        var unconfirmed = Finding(@"C:\test\root\unconfirmed") with { IsConfirmed = false };
        var keepSuggested = Finding(@"C:\test\root\keep") with { SuggestedDecision = CleanupDecision.Keep };
        var blocked = Finding(@"C:\test\root\blocked") with { Status = FindingStatus.Blocked };
        var unfinished = Finding(@"C:\test\root\unfinished") with { IsFullyAnalyzed = false };
        var permanent = Finding(@"C:\test\root\permanent") with { SuggestedDecision = CleanupDecision.DeletePermanently };

        var result = handler.SelectAllEligible(
            [eligibleRecycle, eligibleArchive, unconfirmed, keepSuggested, blocked, unfinished, permanent]);

        result[0].Decision.Should().Be(CleanupDecision.Recycle);
        result[1].Decision.Should().Be(CleanupDecision.Archive);
        result[2].Decision.Should().Be(CleanupDecision.Keep);
        result[3].Decision.Should().Be(CleanupDecision.Keep);
        result[4].Decision.Should().Be(CleanupDecision.Keep);
        result[5].Decision.Should().Be(CleanupDecision.Keep);
        result[6].Decision.Should().Be(CleanupDecision.Keep);
    }

    [Fact]
    public void DeselectAll_resets_only_discoverable_findings()
    {
        var handler = new DecideHandler(new InMemoryProfileStore());
        var selected = Finding(@"C:\test\root\bin") with { Decision = CleanupDecision.Recycle };
        var untouchedDiscovered = Finding(@"C:\test\root\obj");
        var recycled = Finding(@"C:\test\root\recycled") with
        {
            Decision = CleanupDecision.Recycle,
            Status = FindingStatus.Recycled,
        };
        var excluded = Finding(@"C:\test\root\excluded") with
        {
            Decision = CleanupDecision.Exclude,
            Status = FindingStatus.Excluded,
        };
        var archived = Finding(@"C:\test\root\archived") with
        {
            Decision = CleanupDecision.Archive,
            Status = FindingStatus.Archived,
        };

        var result = handler.DeselectAll([selected, untouchedDiscovered, recycled, excluded, archived]);

        result[0].Decision.Should().Be(CleanupDecision.Keep);
        result[1].Decision.Should().Be(CleanupDecision.Keep);
        result[2].Decision.Should().Be(CleanupDecision.Recycle);
        result[3].Decision.Should().Be(CleanupDecision.Exclude);
        result[4].Decision.Should().Be(CleanupDecision.Archive);
    }

    private static Finding Finding(string path)
    {
        return new Finding
        {
            Path = path,
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsConfirmed = true,
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Keep,
        };
    }

    private static Profile Profile()
    {
        return new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = @"C:\test\root" }],
        };
    }
}
