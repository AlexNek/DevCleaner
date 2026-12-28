using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class InvestigateHandlerTests
{
    private static readonly DateTime June = new(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime July = new(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime May = new(2025, 5, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void GetDetails_describes_confirmed_built_in_template_match()
    {
        var (handler, _, _) = CreateHandler();
        var finding = Finding(@"C:\test\root\app\bin") with
        {
            IsConfirmed = true,
            MarkerMatched = "*.csproj",
            ProjectPath = @"C:\test\root\app",
        };

        var details = handler.GetDetails(finding);

        details.Finding.Should().BeSameAs(finding);
        details.TemplateDescription.Should().Be("Build outputs.");
        details.Consequence.Should().Be("Requires rebuild.");
        details.RuleWarning.Should().Be("Build outputs may be regenerated.");
        details.ConfirmationExplanation.Should().Be(
            "Confirmed by project marker '*.csproj'.");
        details.EvidenceExplanation.Should().BeEmpty();
    }

    [Fact]
    public void GetDetails_describes_unconfirmed_user_template_match()
    {
        var (handler, _, _) = CreateHandler();
        var finding = Finding(@"C:\test\root\cache") with
        {
            TemplateId = "user-x",
            TemplateName = "My template",
            IsConfirmed = false,
        };

        var details = handler.GetDetails(finding);

        details.TemplateDescription.Should().Be("User defined template.");
        details.Consequence.Should().Be("User consequence.");
        details.RuleWarning.Should().Be("User warning.");
        details.ConfirmationExplanation.Should().BeEmpty();
    }

    [Fact]
    public void GetDetails_describes_self_confirming_custom_rule()
    {
        var (handler, _, _) = CreateHandler();
        var finding = Finding(@"C:\test\root\cache") with
        {
            TemplateId = "rule-1",
            TemplateName = "Rule 1",
            CustomRuleId = "RULE-1",
            IsConfirmed = true,
            MarkerMatched = null,
        };

        var details = handler.GetDetails(finding);

        details.TemplateDescription.Should().Be("Custom rule description.");
        details.Consequence.Should().BeEmpty();
        details.RuleWarning.Should().Be("Custom rule warning.");
        details.ConfirmationExplanation.Should().Be("No project marker required.");
    }

    [Fact]
    public void GetDetails_describes_confirmed_and_unconfirmed_custom_rule_with_markers()
    {
        var (handler, _, _) = CreateHandler();
        var confirmed = Finding(@"C:\test\root\app\cache") with
        {
            TemplateId = "rule-1",
            TemplateName = "Rule 1",
            CustomRuleId = "rule-1",
            IsConfirmed = true,
            MarkerMatched = "package.json",
            ProjectPath = @"C:\test\root\app",
        };
        var unconfirmed = confirmed with { IsConfirmed = false, MarkerMatched = null };

        handler.GetDetails(confirmed).ConfirmationExplanation.Should().Be(
            "Confirmed by project marker 'package.json'.");
        handler.GetDetails(unconfirmed).ConfirmationExplanation.Should().BeEmpty();
    }

    [Fact]
    public void GetDetails_handles_unknown_template_without_rule_context()
    {
        var (handler, _, _) = CreateHandler();
        var finding = Finding(@"C:\test\root\mystery") with
        {
            TemplateId = "missing",
            IsConfirmed = false,
        };

        var details = handler.GetDetails(finding);

        details.TemplateDescription.Should().BeEmpty();
        details.Consequence.Should().BeEmpty();
        details.RuleWarning.Should().BeEmpty();
        details.ConfirmationExplanation.Should().BeEmpty();
    }

    [Fact]
    public void GetDetails_explains_output_evidence_for_evidence_required_template()
    {
        var (handler, _, _) = CreateHandler();
        var finding = GenericFinding(new OutputEvidence { GeneratedFileCount = 2, GeneratedSample = "app.dll" });

        var details = handler.GetDetails(finding);

        details.ConfirmationExplanation.Should().Be(
            "Confirmed by project marker '*.csproj'.");
        details.EvidenceExplanation.Should().Be(
            "Build output found: 2 generated files, for example 'app.dll'.");
        handler.GetDetails(GenericFinding(null)).EvidenceExplanation.Should().BeEmpty();
    }

    [Fact]
    public void GetDetails_explains_output_folder_declared_by_build_configuration()
    {
        var (handler, _, _) = CreateHandler();
        var finding = GenericFinding(new OutputEvidence
        {
            OtherFileCount = 3,
            OtherSample = "Core.js",
            DeclaredByConfig = "rollup.config.js",
        });

        handler.GetDetails(finding).EvidenceExplanation.Should().Be(
            "Build output folder: declared by project build configuration 'rollup.config.js'.");
    }

    [Fact]
    public void GetDetails_leaves_insufficient_evidence_to_the_finding_warnings_and_explains_authored_content()
    {
        var (handler, _, _) = CreateHandler();
        const string Prefix = "Confirmed by project marker '*.csproj'.";

        var mixed = GenericFinding(new OutputEvidence
        {
            GeneratedFileCount = 1,
            GeneratedSample = "app.dll",
            AuthoredFileCount = 2,
            AuthoredSample = "package.json",
        });
        var unclassified = GenericFinding(new OutputEvidence { OtherFileCount = 1, OtherSample = "release.zip" });
        var empty = GenericFinding(OutputEvidence.Empty);
        var authored = GenericFinding(new OutputEvidence { AuthoredFileCount = 2, AuthoredSample = "package.json" });

        foreach (var finding in new[] { mixed, unclassified, empty })
        {
            var details = handler.GetDetails(finding);
            details.ConfirmationExplanation.Should().Be(Prefix);
            details.EvidenceExplanation.Should().BeEmpty();
        }

        handler.GetDetails(authored).EvidenceExplanation.Should().Be(
            "Hand-written files only: no generated build output was found.");
    }

    [Fact]
    public void GetDetails_reports_positive_verification_checks_and_leaves_failures_to_warnings()
    {
        var (handler, _, _) = CreateHandler();
        var clean = Finding(@"C:\test\root\app\bin") with { SizeBytes = 100 };

        handler.GetDetails(clean).VerificationExplanation.Should().Be(
            "Verified: no protected content · no reparse points · size fully measured.");

        var incomplete = clean with { SizeIsIncomplete = true };
        handler.GetDetails(incomplete).VerificationExplanation.Should().Be(
            "Verified: no protected content · no reparse points.");

        var blocked = clean with { ContainsProtectedContent = true };
        handler.GetDetails(blocked).VerificationExplanation.Should().Be(
            "Verified: no reparse points · size fully measured.");

        var allFailed = clean with
        {
            ContainsProtectedContent = true,
            ContainsReparsePoint = true,
            SizeIsIncomplete = true,
        };
        handler.GetDetails(allFailed).VerificationExplanation.Should().BeEmpty();

        var unanalyzed = clean with { IsFullyAnalyzed = false };
        handler.GetDetails(unanalyzed).VerificationExplanation.Should().BeEmpty();
    }

    [Fact]
    public void GetContents_lists_directories_first_then_files_with_measurements()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\bin\a.dll", 100, June);
        fs.AddFile(@"C:\test\root\bin\sub\b.dll", 50, July);
        fs.AddDirectory(@"C:\test\root\denied");
        fs.SetReadError(@"C:\test\root\denied", "Denied.");
        fs.AddReparseDirectory(@"C:\test\root\link");
        fs.AddFile(@"C:\test\root\readme.txt", 10, May);
        var (handler, _, _) = CreateHandler(fs);

        var result = handler.GetContents(@"C:/test/root/", CancellationToken.None);

        result.Path.Should().Be(@"C:\test\root");
        result.AccessError.Should().BeNull();
        result.Entries.Select(entry => entry.Name).Should().Equal("bin", "denied", "link", "readme.txt");

        var bin = result.Entries[0];
        bin.Path.Should().Be(@"C:\test\root\bin");
        bin.IsDirectory.Should().BeTrue();
        bin.IsReparsePoint.Should().BeFalse();
        bin.SizeBytes.Should().Be(150);
        bin.FileCount.Should().Be(2);
        bin.LastWriteUtc.Should().Be(July);
        bin.IsSizeIncomplete.Should().BeFalse();

        var denied = result.Entries[1];
        denied.IsDirectory.Should().BeTrue();
        denied.SizeBytes.Should().BeNull();
        denied.FileCount.Should().BeNull();
        denied.IsSizeIncomplete.Should().BeTrue();
        denied.LastWriteUtc.Should().Be(FakeFileSystem.DefaultTime);

        var link = result.Entries[2];
        link.Path.Should().Be(@"C:\test\root\link");
        link.IsDirectory.Should().BeTrue();
        link.IsReparsePoint.Should().BeTrue();
        link.SizeBytes.Should().BeNull();
        link.FileCount.Should().BeNull();
        link.IsSizeIncomplete.Should().BeFalse();
        link.LastWriteUtc.Should().Be(FakeFileSystem.DefaultTime);

        var readme = result.Entries[3];
        readme.Path.Should().Be(@"C:\test\root\readme.txt");
        readme.IsDirectory.Should().BeFalse();
        readme.IsReparsePoint.Should().BeFalse();
        readme.SizeBytes.Should().Be(10);
        readme.FileCount.Should().BeNull();
        readme.LastWriteUtc.Should().Be(May);
        readme.IsSizeIncomplete.Should().BeFalse();
    }

    [Fact]
    public void GetContents_does_not_flag_source_files_as_protected_while_measuring()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\bin\Program.cs", 75, June);
        var (handler, _, _) = CreateHandler(fs);

        var result = handler.GetContents(@"C:\test\root", CancellationToken.None);

        var bin = result.Entries.Should().ContainSingle().Subject;
        bin.SizeBytes.Should().Be(75);
        bin.FileCount.Should().Be(1);
        bin.IsSizeIncomplete.Should().BeFalse();
    }

    [Fact]
    public void GetContents_reports_access_error_for_unreadable_or_missing_folder()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory(@"C:\test\root");
        fs.SetReadError(@"C:\test\root", "Access denied.");
        var (handler, _, _) = CreateHandler(fs);

        var unreadable = handler.GetContents(@"C:\test\root\", CancellationToken.None);
        unreadable.Path.Should().Be(@"C:\test\root");
        unreadable.AccessError.Should().Be("Access denied.");
        unreadable.Entries.Should().BeEmpty();

        var missing = handler.GetContents(@"C:\test\missing", CancellationToken.None);
        missing.Path.Should().Be(@"C:\test\missing");
        missing.AccessError.Should().Be("Directory not found.");
        missing.Entries.Should().BeEmpty();
    }

    [Fact]
    public void GetContents_honors_cancellation_before_measuring_directories()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory(@"C:\test\root\sub");
        var (handler, _, _) = CreateHandler(fs);

        Action act = () => handler.GetContents(@"C:\test\root", new CancellationToken(canceled: true));

        act.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void GetLargestFiles_normalizes_folder_path_and_returns_largest_first()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\bin\a.dll", 300, June);
        fs.AddFile(@"C:\test\root\obj\c.dll", 200, June);
        fs.AddFile(@"C:\test\root\bin\b.dll", 100, June);
        var (handler, _, _) = CreateHandler(fs);

        var largest = handler.GetLargestFiles(@"C:/test/root/", 2, CancellationToken.None);

        largest.Select(file => file.Path).Should().Equal(@"C:\test\root\bin\a.dll", @"C:\test\root\obj\c.dll");
        largest.Select(file => file.SizeBytes).Should().Equal(300, 200);
    }

    [Fact]
    public void Open_methods_normalize_paths_before_calling_the_shell()
    {
        var fs = new FakeFileSystem();
        var (handler, shell, _) = CreateHandler(fs);

        handler.OpenContainingFolder(@"C:/test/root/bin/");
        handler.OpenFile(@"C:/test/root/bin/a.dll");

        shell.OpenedContainers.Should().Equal(@"C:\test\root\bin");
        shell.OpenedFiles.Should().Equal(@"C:\test\root\bin\a.dll");
    }

    private static (InvestigateHandler Handler, FakeShellService Shell, InMemoryRuleStore Rules) CreateHandler(
        FakeFileSystem? fileSystem = null)
    {
        var shell = new FakeShellService();
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(new CleanupTemplate
        {
            Id = "dotnet",
            Name = ".NET / C#",
            Description = "Build outputs.",
            Consequence = "Requires rebuild.",
            Warning = "Build outputs may be regenerated.",
            CandidateDirectoryNames = ["bin", "obj"],
            MarkerPatterns = ["*.csproj", "*.sln"],
            IsBuiltIn = true,
        });
        rules.UserTemplates.Add(new CleanupTemplate
        {
            Id = "user-x",
            Name = "My template",
            Description = "User defined template.",
            Consequence = "User consequence.",
            Warning = "User warning.",
            CandidateDirectoryNames = ["cache"],
            MarkerPatterns = ["custom.marker"],
        });
        rules.BuiltInTemplates.Add(new CleanupTemplate
        {
            Id = "generic-output",
            Name = "Generic output folders",
            Description = "Generic output.",
            CandidateDirectoryNames = ["build"],
            MarkerPatterns = ["*.csproj"],
            RequiresOutputEvidence = true,
            IsBuiltIn = true,
        });
        rules.CustomRules.Add(new CustomRule
        {
            Id = "rule-1",
            Name = "Rule 1",
            Description = "Custom rule description.",
            DirectoryName = "cache",
            RequiredProjectMarkers = ["package.json"],
            Warning = "Custom rule warning.",
        });
        return (new InvestigateHandler(fileSystem ?? new FakeFileSystem(), shell, rules), shell, rules);
    }

    private static Finding Finding(string path)
    {
        return new Finding
        {
            Path = path,
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Keep,
        };
    }

    private static Finding GenericFinding(OutputEvidence? evidence)
    {
        return Finding(@"C:\test\root\app\build") with
        {
            TemplateId = "generic-output",
            TemplateName = "Generic output folders",
            IsConfirmed = true,
            MarkerMatched = "*.csproj",
            ProjectPath = @"C:\test\root\app",
            SuggestedDecision = CleanupDecision.Keep,
            OutputEvidence = evidence,
        };
    }
}
