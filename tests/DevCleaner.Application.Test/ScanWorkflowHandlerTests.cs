using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class ScanWorkflowHandlerTests
{
    private const string Root = @"C:\test\root";

    // Signatures written by the earlier detailed-template scheme for ProfileWithRoot() with the
    // retired ide-caches template, or with the short-lived visual-studio-options split.
    private const string LegacyIdeCachesSignature = "CDB5D6DD527E6EEA9B98F98ED214FC246762BD15F95262F02E33724A2895E8C0";
    private const string LegacySplitSignature = "32BB0C8102CACE61B0FB3AB049DA68B77BF859D77C83351CA67385E19C0AC62F";

    [Fact]
    public async Task Scan_discovers_confirmed_candidates_with_measurements()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10, Utc(2025, 1, 1));
        fs.AddFile(@"C:\test\root\app\bin\app.dll", 1000, Utc(2025, 1, 1));
        fs.AddFile(@"C:\test\root\app\bin\sub\x.pdb", 200, Utc(2025, 3, 1));
        fs.AddFile(@"C:\test\root\app\obj\a.o", 500, Utc(2025, 2, 1));
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var handler = CreateHandler(fs, rules);
        var findingProgress = new RecordingProgress<Finding>();
        var scanProgress = new RecordingProgress<ScanProgress>();

        var profile = ProfileWithRoot("dotnet");
        var result = await handler.ScanAsync(profile, new UserSettings(), findingProgress, scanProgress, CancellationToken.None);

        result.WasCancelled.Should().BeFalse();
        result.Warnings.Should().BeEmpty();
        result.RootWarnings.Should().BeEmpty();
        result.Findings.Should().HaveCount(2);

        var bin = result.Findings.Single(finding => finding.Path == @"C:\test\root\app\bin");
        bin.RootPath.Should().Be(Root);
        bin.TemplateId.Should().Be("dotnet");
        bin.TemplateName.Should().Be(".NET / C#");
        bin.CustomRuleId.Should().BeNull();
        bin.ProjectPath.Should().Be(@"C:\test\root\app");
        bin.IsConfirmed.Should().BeTrue();
        bin.MarkerMatched.Should().Be("*.csproj");
        bin.SizeBytes.Should().Be(1200);
        bin.FileCount.Should().Be(2);
        bin.LastWriteUtc.Should().Be(Utc(2025, 3, 1));
        bin.IsFullyAnalyzed.Should().BeTrue();
        bin.Status.Should().Be(FindingStatus.Discovered);
        bin.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        bin.Decision.Should().Be(CleanupDecision.Keep);

        var obj = result.Findings.Single(finding => finding.Path == @"C:\test\root\app\obj");
        obj.SizeBytes.Should().Be(500);
        obj.FileCount.Should().Be(1);
        obj.LastWriteUtc.Should().Be(Utc(2025, 2, 1));

        findingProgress.Reports.Should().Contain(finding => finding.Path == bin.Path && finding.IsFullyAnalyzed);
        findingProgress.Reports.Should().Contain(finding => finding.Path == obj.Path && !finding.IsFullyAnalyzed);
        scanProgress.Reports.Should().Contain(progress => progress.Phase == ScanPhase.Discovering);
        var lastAnalyzing = scanProgress.Reports.Last(progress => progress.Phase == ScanPhase.Analyzing);
        lastAnalyzing.CandidatesFound.Should().Be(2);
    }

    [Fact]
    public async Task Scan_returns_the_findings_of_the_injected_engine()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10, Utc(2025, 1, 1));
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var fixedFinding = new Finding
        {
            Path = @"C:\test\root\app\bin",
            RootPath = Root,
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
        };
        var handler = CreateHandler(fs, rules, engine: new FakeScanEngine(fixedFinding));

        var result = await handler.ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        result.Findings.Should().Equal(fixedFinding);
        result.WasCancelled.Should().BeFalse();
    }

    [Fact]
    public async Task Scan_keeps_unconfirmed_candidate_with_warning()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\loose\bin\a.dll", 10);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate() with { IsBuiltIn = false });

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\loose\bin");
        finding.IsConfirmed.Should().BeFalse();
        finding.MarkerMatched.Should().BeNull();
        finding.ProjectPath.Should().Be(@"C:\test\root\loose");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        finding.Warnings.Should().Equal(
            "Unconfirmed: no project marker (*.csproj, *.vbproj, *.fsproj, *.vjsproj) found; this folder may belong to a different layout — inspect before acting.");
    }

    [Fact]
    public async Task Scan_skips_built_in_template_candidate_without_project_marker()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\loose\bin\a.dll", 10);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        result.Findings.Should().BeEmpty();
        result.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_confirms_candidate_beside_vjsproj_project_file()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\legacy\Legacy.vjsproj", 10);
        fs.AddFile(@"C:\test\root\legacy\bin\legacy.dll", 20);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.IsConfirmed.Should().BeTrue();
        finding.MarkerMatched.Should().Be("*.vjsproj");
        finding.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_confirms_eclipse_java_bin_beside_eclipse_project_metadata()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\eclipse\.project", 10);
        fs.AddFile(@"C:\test\root\eclipse\bin\App.class", 20);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(EclipseJavaTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("java-eclipse"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\eclipse\bin");
        finding.TemplateId.Should().Be("java-eclipse");
        finding.IsConfirmed.Should().BeTrue();
        finding.MarkerMatched.Should().Be(".project");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.IsGeneratedOutput.Should().BeTrue();
        finding.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_auto_detects_standard_built_in_templates_without_root_selection()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\eclipse\.project", 10);
        fs.AddFile(@"C:\test\root\eclipse\bin\App.class", 20);
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\obj\a.o", 30);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        rules.BuiltInTemplates.Add(EclipseJavaTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot(),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        result.Findings.Should().HaveCount(2);
        result.Findings.Should().Contain(finding => finding.Path == @"C:\test\root\eclipse\bin" && finding.TemplateId == "java-eclipse");
        result.Findings.Should().Contain(finding => finding.Path == @"C:\test\root\app\obj" && finding.TemplateId == "dotnet");
    }

    [Fact]
    public async Task Scan_skips_built_in_templates_hidden_in_settings()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\eclipse\.project", 10);
        fs.AddFile(@"C:\test\root\eclipse\bin\App.class", 20);
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\obj\a.o", 30);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        rules.BuiltInTemplates.Add(EclipseJavaTemplate());
        var settings = new UserSettings { HiddenBuiltInTemplateIds = ["JAVA-ECLIPSE"] };

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot(),
            settings,
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.TemplateId.Should().Be("dotnet");
        finding.Path.Should().Be(@"C:\test\root\app\obj");
    }

    [Fact]
    public async Task Scan_auto_detects_built_in_templates_and_requires_opt_in_for_user_templates()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\package.json", 10);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\index.js", 300);
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 30);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(JsTemplate());
        rules.UserTemplates.Add(DotnetTemplate() with { Id = "user-dotnet", IsBuiltIn = false });

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot(),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.TemplateId.Should().Be("javascript-typescript");
        finding.Path.Should().Be(@"C:\test\root\web\node_modules");
    }

    [Fact]
    public async Task Scan_blocks_candidate_containing_protected_source()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\Program.cs", 50);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Status.Should().Be(FindingStatus.Blocked);
        finding.ContainsProtectedContent.Should().BeTrue();
        finding.ProtectedContentDetail.Should().Be("source file 'Program.cs' at 'C:\\test\\root\\app\\bin\\Program.cs'");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        finding.IsFullyAnalyzed.Should().BeTrue();
        finding.SizeBytes.Should().Be(50);
        finding.Warnings.Should().Equal(
            "Blocked: protected content (source file 'Program.cs' at 'C:\\test\\root\\app\\bin\\Program.cs').");
    }

    [Fact]
    public async Task Scan_allows_source_and_project_files_inside_confirmed_generated_output()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\Program.cs", 50);
        fs.AddFile(@"C:\test\root\app\bin\Directory.Build.props", 20);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate() with { IsGeneratedOutput = true });

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.IsConfirmed.Should().BeTrue();
        finding.IsGeneratedOutput.Should().BeTrue();
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.ContainsProtectedContent.Should().BeFalse();
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.SizeBytes.Should().Be(70);
        finding.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_keeps_unconfirmed_generated_output_candidate_protected()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\loose\bin\Program.cs", 50);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate() with { IsGeneratedOutput = true, IsBuiltIn = false });

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.IsConfirmed.Should().BeFalse();
        finding.IsGeneratedOutput.Should().BeTrue();
        finding.Status.Should().Be(FindingStatus.Blocked);
        finding.ContainsProtectedContent.Should().BeTrue();
        finding.ProtectedContentDetail.Should().Be("source file 'Program.cs' at 'C:\\test\\root\\loose\\bin\\Program.cs'");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
    }

    [Fact]
    public async Task Scan_allows_generated_java_sources_inside_confirmed_gradle_build()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\build.gradle", 10);
        fs.AddFile(@"C:\test\root\app\build\generated\source\buildConfig\release\BuildConfig.java", 50);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GradleTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("java-gradle"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.IsConfirmed.Should().BeTrue();
        finding.IsGeneratedOutput.Should().BeTrue();
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.ContainsProtectedContent.Should().BeFalse();
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_blocks_candidate_containing_reparse_point()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddDirectory(@"C:\test\root\app\bin");
        fs.AddReparseDirectory(@"C:\test\root\app\bin\link");
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Status.Should().Be(FindingStatus.Blocked);
        finding.ContainsReparsePoint.Should().BeTrue();
        finding.ReparsePointDetail.Should().Be("reparse point 'C:\\test\\root\\app\\bin\\link'");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        finding.Warnings.Should().Equal(
            "Blocked: reparse point (reparse point 'C:\\test\\root\\app\\bin\\link').");
    }

    [Fact]
    public async Task Scan_allows_source_files_in_dependency_folder_and_does_not_traverse_it()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\package.json", 10);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\index.js", 300);
        fs.AddFile(@"C:\test\root\web\node_modules\sub\bin\nested.js", 20);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(JsTemplate());
        rules.CustomRules.Add(new CustomRule { Id = "rule-bin", Name = "bin rule", DirectoryName = "bin" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root, EnabledTemplateIds = ["javascript-typescript"] }],
            CustomRuleIds = ["rule-bin"],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\web\node_modules");
        finding.IsDependencyFolder.Should().BeTrue();
        finding.IsConfirmed.Should().BeTrue();
        finding.MarkerMatched.Should().Be("package.json");
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.ContainsProtectedContent.Should().BeFalse();
        finding.SizeBytes.Should().Be(320);
        finding.FileCount.Should().Be(2);
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
    }

    [Fact]
    public async Task Scan_blocks_dependency_folder_shipping_solution_under_paranoid_level()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\package.json", 10);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\example\fullbench-dll.sln", 40);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(JsTemplate());

        var profile = ProfileWithRoot("javascript-typescript") with { ProtectionLevel = ProtectionLevel.Paranoid };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Status.Should().Be(FindingStatus.Blocked);
        finding.ContainsProtectedContent.Should().BeTrue();
        finding.ProtectedContentDetail.Should().Be(
            @"project/solution file 'fullbench-dll.sln' at 'C:\test\root\web\node_modules\pkg\example\fullbench-dll.sln'");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
    }

    [Fact]
    public async Task Scan_allows_package_solution_in_confirmed_dependency_folder_under_balanced_level()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\package.json", 10);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\example\fullbench-dll.sln", 40);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\index.js", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(JsTemplate());
        var profile = ProfileWithRoot("javascript-typescript") with { ProtectionLevel = ProtectionLevel.Balanced };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.IsDependencyFolder.Should().BeTrue();
        finding.IsConfirmed.Should().BeTrue();
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.ContainsProtectedContent.Should().BeFalse();
        finding.SizeBytes.Should().Be(140);
        finding.FileCount.Should().Be(2);
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_blocks_version_control_metadata_in_dependency_folder_under_balanced_level()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\package.json", 10);
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\.git\config", 20);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(JsTemplate());
        var profile = ProfileWithRoot("javascript-typescript") with { ProtectionLevel = ProtectionLevel.Balanced };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Status.Should().Be(FindingStatus.Blocked);
        finding.ContainsProtectedContent.Should().BeTrue();
        finding.ProtectedContentDetail.Should().Be(
            @"version-control metadata '.git' at 'C:\test\root\web\node_modules\pkg\.git'");
    }

    [Fact]
    public async Task Scan_blocks_unconfirmed_dependency_folder_with_package_solution_under_balanced_level()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\web\node_modules\pkg\example\fullbench-dll.sln", 40);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(JsTemplate() with { IsBuiltIn = false });
        var profile = ProfileWithRoot("javascript-typescript") with { ProtectionLevel = ProtectionLevel.Balanced };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.IsConfirmed.Should().BeFalse();
        finding.Status.Should().Be(FindingStatus.Blocked);
        finding.ContainsProtectedContent.Should().BeTrue();
        finding.ProtectedContentDetail.Should().Be(
            @"project/solution file 'fullbench-dll.sln' at 'C:\test\root\web\node_modules\pkg\example\fullbench-dll.sln'");
    }

    [Fact]
    public async Task Scan_blocks_solution_outside_dependency_store_under_balanced_level()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\cache\Notes.sln", 40);
        var rules = new InMemoryRuleStore();
        rules.CustomRules.Add(new CustomRule { Id = "rule-cache", Name = "Cache rule", DirectoryName = "cache" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root }],
            CustomRuleIds = ["rule-cache"],
            ProtectionLevel = ProtectionLevel.Balanced,
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Status.Should().Be(FindingStatus.Blocked);
        finding.ContainsProtectedContent.Should().BeTrue();
        finding.ProtectedContentDetail.Should().Be(@"project/solution file 'Notes.sln' at 'C:\test\root\app\cache\Notes.sln'");
    }

    [Fact]
    public async Task Scan_allows_package_shipped_msbuild_files_in_legacy_nuget_packages_folder()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\MyApp.sln", 10);
        fs.AddFile(@"C:\test\root\app\packages\Microsoft.Net.Compilers.2.4.0\tools\Microsoft.CSharp.Core.targets", 30);
        fs.AddFile(@"C:\test\root\app\packages\Some.Package.1.0.0\build\Some.Package.props", 20);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(NuGetPackagesTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("nuget-packages"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\packages");
        finding.IsDependencyFolder.Should().BeTrue();
        finding.IsConfirmed.Should().BeTrue();
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.ContainsProtectedContent.Should().BeFalse();
        finding.SizeBytes.Should().Be(50);
        finding.FileCount.Should().Be(2);
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        finding.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_does_not_attach_custom_rule_warning_to_finding()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\cache\a.bin", 10);
        var rules = new InMemoryRuleStore();
        rules.CustomRules.Add(new CustomRule
        {
            Id = "rule-cache",
            Name = "Cache rule",
            DirectoryName = "cache",
            Warning = "Cache may be expensive to rebuild.",
        });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root }],
            CustomRuleIds = ["rule-cache"],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.IsConfirmed.Should().BeTrue();
        finding.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_applies_absolute_and_relative_exclusions_and_archive_directory()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        fs.AddFile(@"C:\test\root\app\obj\b.dll", 100);
        fs.AddFile(@"C:\test\root\keep\App.csproj", 10);
        fs.AddFile(@"C:\test\root\keep\bin\c.dll", 100);
        fs.AddFile(@"C:\test\root\archive\App.csproj", 10);
        fs.AddFile(@"C:\test\root\archive\bin\d.dll", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var profile = ProfileWithRoot("dotnet") with
        {
            Exclusions = [@"C:\test\root\app\obj", "keep"],
            ArchiveDirectory = @"C:\test\root\archive",
        };
        var settings = new UserSettings { DefaultArchiveDirectory = @"C:\test\default-archive" };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, settings, null, null, CancellationToken.None);

        result.Findings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\root\app\bin");
    }

    [Fact]
    public async Task Scan_excludes_archive_directory_resolved_from_settings()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        fs.AddFile(@"C:\test\root\archive\App.csproj", 10);
        fs.AddFile(@"C:\test\root\archive\bin\d.dll", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var settings = new UserSettings { DefaultArchiveDirectory = @"C:\test\root\archive" };

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            settings,
            null,
            null,
            CancellationToken.None);

        result.Findings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\root\app\bin");
    }

    [Fact]
    public async Task Scan_warns_about_relative_and_missing_roots()
    {
        var fs = new FakeFileSystem();
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots =
            [
                new RootConfiguration { Path = @"relative\root", EnabledTemplateIds = ["dotnet"] },
                new RootConfiguration { Path = @"C:\test\missing", EnabledTemplateIds = ["dotnet"] },
            ],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        result.Findings.Should().BeEmpty();
        result.RootWarnings.Should().BeEmpty();
        result.Warnings.Should().Equal(
            @"Root 'relative\root' is not an absolute path and was skipped.",
            @"Root 'C:\test\missing' does not exist and was skipped.");
    }

    [Fact]
    public async Task Scan_reports_unreadable_root_and_candidate()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        fs.SetReadError(@"C:\test\root\app\bin", "Denied.");
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Status.Should().Be(FindingStatus.Inaccessible);
        finding.FailureReason.Should().Be("Denied.");
        finding.SizeBytes.Should().BeNull();
        finding.FileCount.Should().BeNull();
        finding.LastWriteUtc.Should().BeNull();
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        finding.IsFullyAnalyzed.Should().BeTrue();
        result.Warnings.Should().Contain(@"Cannot read 'C:\test\root\app\bin': Denied.");
    }

    [Fact]
    public async Task Scan_adds_root_warning_when_root_listing_fails()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory(Root);
        fs.SetReadError(Root, "Access denied.");
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        result.Findings.Should().BeEmpty();
        var rootWarning = result.RootWarnings.Should().ContainSingle().Subject;
        rootWarning.RootPath.Should().Be(Root);
        rootWarning.Message.Should().Be(@"Root 'C:\test\root' could not be read: Access denied.");
        result.Warnings.Should().Equal(
            @"Cannot read 'C:\test\root': Access denied.",
            @"Root 'C:\test\root' could not be read: Access denied.");
    }

    [Fact]
    public async Task Scan_returns_cancelled_when_token_already_cancelled()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            cts.Token);

        result.WasCancelled.Should().BeTrue();
        result.Findings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_computes_staleness_suggestions_with_profile_threshold()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\a\App.csproj", 10, Utc(2026, 1, 1));
        fs.AddFile(@"C:\test\root\a\bin\old.dll", 100, Utc(2025, 6, 1));
        fs.AddFile(@"C:\test\root\b\App.csproj", 10, Utc(2026, 1, 1));
        fs.AddFile(@"C:\test\root\b\dist\old.txt", 100, Utc(2025, 6, 1));
        fs.AddFile(@"C:\test\root\c\cache\old.tmp", 100, Utc(2025, 6, 1));
        fs.AddFile(@"C:\test\root\d\cache\new.tmp", 100, Utc(2026, 1, 10));
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        rules.BuiltInTemplates.Add(new CleanupTemplate
        {
            Id = "generic-output",
            Name = "Generic output",
            CandidateDirectoryNames = ["dist"],
            MarkerPatterns = ["*.csproj"],
            IsBuildArtifact = false,
            SuggestedDecision = CleanupDecision.Recycle,
        });
        rules.CustomRules.Add(new CustomRule { Id = "rule-cache", Name = "Cache", DirectoryName = "cache" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root, EnabledTemplateIds = ["dotnet", "generic-output"] }],
            CustomRuleIds = ["rule-cache"],
            AgeThresholdDays = 30,
        };
        var settings = new UserSettings { AgeThresholdDays = 1095 };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, settings, null, null, CancellationToken.None);

        result.Findings.Should().HaveCount(4);
        result.Findings.Single(f => f.Path == @"C:\test\root\a\bin").SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        result.Findings.Single(f => f.Path == @"C:\test\root\b\dist").SuggestedDecision.Should().Be(CleanupDecision.Archive);
        var staleRule = result.Findings.Single(f => f.Path == @"C:\test\root\c\cache");
        staleRule.SuggestedDecision.Should().Be(CleanupDecision.Archive);
        staleRule.CustomRuleId.Should().Be("rule-cache");
        staleRule.TemplateId.Should().Be("rule-cache");
        staleRule.TemplateName.Should().Be("Cache");
        staleRule.IsConfirmed.Should().BeTrue();
        staleRule.MarkerMatched.Should().BeNull();
        staleRule.ProjectPath.Should().Be(@"C:\test\root\c");
        result.Findings.Single(f => f.Path == @"C:\test\root\d\cache").SuggestedDecision.Should().Be(CleanupDecision.Recycle);
    }

    [Fact]
    public async Task Scan_marks_nested_candidates_with_nearest_enclosing_candidate()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\outer\a.tmp", 10);
        fs.AddFile(@"C:\test\root\outer\inner\b.tmp", 20);
        fs.AddFile(@"C:\test\root\outer\inner\inner\c.tmp", 30);
        var rules = new InMemoryRuleStore();
        rules.CustomRules.Add(new CustomRule { Id = "rule-outer", Name = "Outer", DirectoryName = "outer" });
        rules.CustomRules.Add(new CustomRule { Id = "rule-inner", Name = "Inner", RelativePathPattern = "**/inner" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root }],
            CustomRuleIds = ["rule-outer", "rule-inner"],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        result.Findings.Should().HaveCount(3);
        var outer = result.Findings.Single(f => f.Path == @"C:\test\root\outer");
        outer.ParentCandidatePath.Should().BeNull();
        outer.IsNested.Should().BeFalse();
        var inner = result.Findings.Single(f => f.Path == @"C:\test\root\outer\inner");
        inner.ParentCandidatePath.Should().Be(@"C:\test\root\outer");
        inner.IsNested.Should().BeTrue();
        var deepest = result.Findings.Single(f => f.Path == @"C:\test\root\outer\inner\inner");
        deepest.ParentCandidatePath.Should().Be(@"C:\test\root\outer\inner");
    }

    [Fact]
    public async Task Scan_records_elapsed_time_from_start_to_finish()
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        disk.AddFile(@"C:\test\root\app\bin\app.dll", 1000);
        var clock = new FakeClock();
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var fs = new TickingFileSystem(disk, clock, TimeSpan.FromSeconds(12.4));

        var result = await CreateHandler(fs, rules, clock).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        result.Elapsed.Should().Be(TimeSpan.FromSeconds(12.4));
    }

    [Fact]
    public async Task Scan_skips_nested_configured_roots_with_warning()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots =
            [
                new RootConfiguration { Path = Root, EnabledTemplateIds = ["dotnet"] },
                new RootConfiguration { Path = @"C:\test\root\app", EnabledTemplateIds = ["dotnet"] },
            ],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        result.Findings.Should().ContainSingle().Which.Path.Should().Be(@"C:\test\root\app\bin");
        result.RootWarnings.Should().BeEmpty();
        result.Warnings.Should().Equal(@"Root 'C:\test\root\app' is inside another configured root and was skipped.");
    }

    [Fact]
    public async Task Scan_includes_nested_candidate_contents_in_parent_measurement_once()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\outer\a.tmp", 10, Utc(2025, 1, 1));
        fs.AddFile(@"C:\test\root\outer\inner\b.tmp", 20, Utc(2025, 4, 1));
        fs.AddFile(@"C:\test\root\outer\inner\inner\c.tmp", 30, Utc(2025, 2, 1));
        var rules = new InMemoryRuleStore();
        rules.CustomRules.Add(new CustomRule { Id = "rule-outer", Name = "Outer", DirectoryName = "outer" });
        rules.CustomRules.Add(new CustomRule { Id = "rule-inner", Name = "Inner", RelativePathPattern = "**/inner" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root }],
            CustomRuleIds = ["rule-outer", "rule-inner"],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        result.Findings.Should().HaveCount(3);
        var outer = result.Findings.Single(f => f.Path == @"C:\test\root\outer");
        outer.SizeBytes.Should().Be(60);
        outer.FileCount.Should().Be(3);
        outer.LastWriteUtc.Should().Be(Utc(2025, 4, 1));
        outer.IsFullyAnalyzed.Should().BeTrue();
        var inner = result.Findings.Single(f => f.Path == @"C:\test\root\outer\inner");
        inner.SizeBytes.Should().Be(50);
        inner.FileCount.Should().Be(2);
        inner.LastWriteUtc.Should().Be(Utc(2025, 4, 1));
        var deepest = result.Findings.Single(f => f.Path == @"C:\test\root\outer\inner\inner");
        deepest.SizeBytes.Should().Be(30);
        deepest.FileCount.Should().Be(1);
        deepest.LastWriteUtc.Should().Be(Utc(2025, 2, 1));
    }

    [Fact]
    public async Task Scan_blocks_parent_when_nested_candidate_contains_protected_content()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\outer\a.tmp", 10);
        fs.AddFile(@"C:\test\root\outer\inner\notes.cs", 20);
        var rules = new InMemoryRuleStore();
        rules.CustomRules.Add(new CustomRule { Id = "rule-outer", Name = "Outer", DirectoryName = "outer" });
        rules.CustomRules.Add(new CustomRule { Id = "rule-inner", Name = "Inner", RelativePathPattern = "**/inner" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root }],
            CustomRuleIds = ["rule-outer", "rule-inner"],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var inner = result.Findings.Single(f => f.Path == @"C:\test\root\outer\inner");
        inner.Status.Should().Be(FindingStatus.Blocked);
        inner.ContainsProtectedContent.Should().BeTrue();
        inner.ProtectedContentDetail.Should().Be(@"source file 'notes.cs' at 'C:\test\root\outer\inner\notes.cs'");
        inner.SuggestedDecision.Should().Be(CleanupDecision.Keep);

        var outer = result.Findings.Single(f => f.Path == @"C:\test\root\outer");
        outer.Status.Should().Be(FindingStatus.Blocked);
        outer.ContainsProtectedContent.Should().BeTrue();
        outer.ProtectedContentDetail.Should().Be(@"source file 'notes.cs' at 'C:\test\root\outer\inner\notes.cs'");
        outer.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        outer.SizeBytes.Should().Be(30);
        outer.FileCount.Should().Be(2);
        outer.Warnings.Should().Contain(
            @"Blocked: protected content (source file 'notes.cs' at 'C:\test\root\outer\inner\notes.cs').");
    }

    [Fact]
    public async Task Scan_blocks_full_check_parent_when_generated_output_child_holds_project_file()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\outer\build.gradle", 10);
        fs.AddFile(@"C:\test\root\outer\build\App.csproj", 40);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GradleTemplate());
        rules.CustomRules.Add(new CustomRule { Id = "rule-outer", Name = "Outer", DirectoryName = "outer" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root, EnabledTemplateIds = ["java-gradle"] }],
            CustomRuleIds = ["rule-outer"],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var build = result.Findings.Single(f => f.Path == @"C:\test\root\outer\build");
        build.Status.Should().Be(FindingStatus.Discovered);
        build.ContainsProtectedContent.Should().BeFalse();
        build.SizeBytes.Should().Be(40);
        build.SuggestedDecision.Should().Be(CleanupDecision.Recycle);

        var outer = result.Findings.Single(f => f.Path == @"C:\test\root\outer");
        outer.Status.Should().Be(FindingStatus.Blocked);
        outer.ContainsProtectedContent.Should().BeTrue();
        outer.ProtectedContentDetail.Should().Be(@"project/solution file 'App.csproj' at 'C:\test\root\outer\build\App.csproj'");
        outer.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        outer.SizeBytes.Should().Be(50);
        outer.FileCount.Should().Be(2);
    }

    [Fact]
    public async Task Scan_reuses_saved_discovery_index_for_unchanged_directories_and_refreshes_measurements()
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        disk.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var indexStore = new InMemoryScanIndexStore();
        var firstCounter = new CountingFileSystem(disk);

        var first = await CreateHandler(firstCounter, rules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        first.Findings.Should().ContainSingle();
        indexStore.SaveCalls.Should().Be(1);
        indexStore.Indexes["p"].Directories.Select(entry => entry.Path).Should().Equal(
            Root,
            @"C:\test\root\app",
            @"C:\test\root\app\bin");
        indexStore.Indexes["p"].Directories.Single(entry => entry.Path == @"C:\test\root\app")
            .MarkerPatterns.Should().Equal("*.csproj");

        disk.AddFile(@"C:\test\root\app\bin\a.dll", 250);
        var secondCounter = new CountingFileSystem(disk);

        var second = await CreateHandler(secondCounter, rules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        secondCounter.ListedPaths.Should().Equal(Root);
        secondCounter.MeasuredPaths.Should().Equal(@"C:\test\root\app\bin");
        var finding = second.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\bin");
        finding.SizeBytes.Should().Be(250);
        finding.FileCount.Should().Be(1);
    }

    [Fact]
    public async Task Scan_relists_changed_directory_and_finds_new_candidate()
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        disk.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var indexStore = new InMemoryScanIndexStore();
        await CreateHandler(disk, rules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        disk.AddFile(@"C:\test\root\app\obj\b.dll", 50);
        disk.SetDirectoryLastWriteTimeUtc(@"C:\test\root\app", FakeFileSystem.DefaultTime.AddMinutes(5));
        var counter = new CountingFileSystem(disk);

        var result = await CreateHandler(counter, rules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        counter.ListedPaths.Should().Equal(Root, @"C:\test\root\app", @"C:\test\root\app\obj");
        result.Findings.Select(finding => finding.Path).Should().Equal(
            @"C:\test\root\app\bin",
            @"C:\test\root\app\obj");
        result.Findings.Single(finding => finding.Path == @"C:\test\root\app\obj").SizeBytes.Should().Be(50);
    }

    [Fact]
    public async Task Scan_invalidates_index_when_the_discovery_signature_changes()
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        disk.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var indexStore = new InMemoryScanIndexStore();
        await CreateHandler(disk, rules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var counter = new CountingFileSystem(disk);
        var changedProfile = ProfileWithRoot("dotnet") with { Exclusions = ["keep"] };
        var result = await CreateHandler(counter, rules, indexStore: indexStore).ScanAsync(
            changedProfile,
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        counter.ListDirectoryCalls.Should().Be(4);
        result.Findings.Should().ContainSingle();
        indexStore.SaveCalls.Should().Be(2);
    }

    [Fact]
    public async Task Scan_reuses_saved_index_when_only_template_metadata_changes()
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        disk.AddFile(@"C:\test\root\app\TestResults\dump.dmp", 100);
        var firstRules = new InMemoryRuleStore();
        firstRules.BuiltInTemplates.Add(IdeCachesTemplate());
        var indexStore = new InMemoryScanIndexStore();
        await CreateHandler(disk, firstRules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot(),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var secondRules = new InMemoryRuleStore();
        secondRules.BuiltInTemplates.Add(TestResultsTemplate());
        var counter = new CountingFileSystem(disk);
        var result = await CreateHandler(counter, secondRules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot(),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        counter.ListedPaths.Should().NotContain(@"C:\test\root\app");
        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\TestResults");
        finding.TemplateId.Should().Be("test-results");
        indexStore.SaveCalls.Should().Be(2);
    }

    [Fact]
    public async Task Scan_invalidates_index_when_marker_patterns_change()
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        disk.AddFile(@"C:\test\root\app\bin\a.dll", 100);
        var firstRules = new InMemoryRuleStore();
        firstRules.BuiltInTemplates.Add(DotnetTemplate());
        var indexStore = new InMemoryScanIndexStore();
        await CreateHandler(disk, firstRules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var secondRules = new InMemoryRuleStore();
        secondRules.BuiltInTemplates.Add(DotnetTemplate() with { MarkerPatterns = ["*.vbproj"] });
        var counter = new CountingFileSystem(disk);
        await CreateHandler(counter, secondRules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        counter.ListedPaths.Should().Contain(@"C:\test\root\app");
        indexStore.SaveCalls.Should().Be(2);
    }

    [Fact]
    public async Task Scan_reuses_index_saved_with_the_legacy_ide_caches_signature()
    {
        var counter = await Rescan_with_rewritten_signature(LegacyIdeCachesSignature);

        counter.ListedPaths.Should().NotContain(@"C:\test\root\app");
    }

    [Fact]
    public async Task Scan_reuses_index_saved_with_the_legacy_split_template_signature()
    {
        var counter = await Rescan_with_rewritten_signature(LegacySplitSignature);

        counter.ListedPaths.Should().NotContain(@"C:\test\root\app");
    }

    [Fact]
    public async Task Scan_drops_generic_output_folder_holding_only_hand_authored_files()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\Samples\Sample.csproj", 10);
        fs.AddFile(@"C:\test\root\Samples\Build\BuildSample.cs", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());
        var findingProgress = new RecordingProgress<Finding>();

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            findingProgress,
            null,
            CancellationToken.None);

        result.Findings.Should().BeEmpty();
        result.Warnings.Should().BeEmpty();
        findingProgress.Reports.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_drops_generic_output_folder_of_vendored_package_under_wwwroot()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\BlogLibrary\BlogLibrary.csproj", 10);
        fs.AddFile(@"C:\test\root\BlogLibrary\package.json", 20);
        fs.AddFile(@"C:\test\root\BlogLibrary\wwwroot\plugins\ionicons\package.json", 30);
        fs.AddFile(@"C:\test\root\BlogLibrary\wwwroot\plugins\ionicons\dist\loader\package.json", 40);
        fs.AddFile(@"C:\test\root\BlogLibrary\wwwroot\plugins\ionicons\dist\ionicons\p-1563a874.system.js", 500);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());
        var findingProgress = new RecordingProgress<Finding>();

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            findingProgress,
            null,
            CancellationToken.None);

        result.Findings.Should().BeEmpty();
        findingProgress.Reports.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_reports_generic_output_folder_of_project_nested_in_another_project()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\BlogLibrary\BlogLibrary.csproj", 10);
        fs.AddFile(@"C:\test\root\BlogLibrary\package.json", 20);
        fs.AddFile(@"C:\test\root\BlogLibrary\ClientApp\package.json", 30);
        fs.AddFile(@"C:\test\root\BlogLibrary\ClientApp\dist\app.bundle.js", 500);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\BlogLibrary\ClientApp\dist");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
    }

    [Fact]
    public async Task Scan_suggests_recycle_for_generic_output_folder_with_generated_evidence()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\build\app.dll", 1000);
        fs.AddFile(@"C:\test\root\app\build\app.pdb", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());
        var findingProgress = new RecordingProgress<Finding>();

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            findingProgress,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\build");
        finding.IsConfirmed.Should().BeTrue();
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.Warnings.Should().BeEmpty();
        finding.OutputEvidence.Should().NotBeNull();
        finding.OutputEvidence!.GeneratedFileCount.Should().Be(2);
        finding.OutputEvidence.AuthoredFileCount.Should().Be(0);
        findingProgress.Reports.Should().Contain(report => report.Path == finding.Path && report.IsFullyAnalyzed);
    }

    [Fact]
    public async Task Scan_suggests_recycle_for_unhashed_bundle_output_alongside_copied_assets()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\package.json", 10);
        fs.AddFile(@"C:\test\root\app\dist\game.bundle.js", 28184);
        fs.AddFile(@"C:\test\root\app\dist\index.html", 2007);
        fs.AddFile(@"C:\test\root\app\dist\css\style.css", 5128);
        fs.AddFile(@"C:\test\root\app\dist\balls\ball0.svg", 175);
        fs.AddFile(@"C:\test\root\app\dist\highscore.txt", 2);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\dist");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.Warnings.Should().BeEmpty();
        finding.OutputEvidence.Should().NotBeNull();
        finding.OutputEvidence!.GeneratedFileCount.Should().Be(1);
        finding.OutputEvidence.GeneratedSample.Should().Be("game.bundle.js");
    }

    [Fact]
    public async Task Scan_suggests_recycle_when_build_configuration_declares_generic_output_folder()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\package.json", 10, text: "{ \"scripts\": { \"bundle\": \"rollup -c\" } }");
        fs.AddFile(
            @"C:\test\root\app\rollup.config.js",
            240,
            text: "export default { input: 'src/index.ts', output: { dir: \"dist\", chunkFileNames: \"[name].js\", format: \"es\" } };");
        fs.AddFile(@"C:\test\root\app\dist\ContentScript.js", 830);
        fs.AddFile(@"C:\test\root\app\dist\Core.js", 1399);
        fs.AddFile(@"C:\test\root\app\dist\CoreInternal.js", 5527);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\dist");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.Warnings.Should().BeEmpty();
        finding.OutputEvidence.Should().NotBeNull();
        finding.OutputEvidence!.GeneratedFileCount.Should().Be(0);
        finding.OutputEvidence.OtherFileCount.Should().Be(3);
        finding.OutputEvidence.DeclaredByConfig.Should().Be("rollup.config.js");
    }

    [Fact]
    public async Task Scan_warns_for_generic_output_folder_when_build_configuration_declares_another_directory()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\package.json", 10, text: "{ \"scripts\": { \"bundle\": \"rollup -c\" } }");
        fs.AddFile(
            @"C:\test\root\app\rollup.config.js",
            240,
            text: "export default { output: { dir: \"build\", chunkFileNames: \"[name].js\" } };");
        fs.AddFile(@"C:\test\root\app\dist\ContentScript.js", 830);
        fs.AddFile(@"C:\test\root\app\dist\Core.js", 1399);
        fs.AddFile(@"C:\test\root\app\dist\CoreInternal.js", 5527);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\dist");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        finding.Warnings.Should().ContainSingle().Which.Should().Be(
            "No build output recognized: the 3 files (for example 'ContentScript.js') do not look generated. Check the folder yourself before removing it.");
        finding.OutputEvidence!.DeclaredByConfig.Should().BeNull();
    }

    [Fact]
    public async Task Scan_warns_when_generic_output_folder_mixes_generated_and_hand_authored_files()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\package.json", 10);
        fs.AddFile(@"C:\test\root\app\dist\index-a1b2c3d4.js", 1000);
        fs.AddFile(@"C:\test\root\app\dist\package.json", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\dist");
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        finding.Warnings.Should().ContainSingle().Which.Should().Be(
            "Mixed content: generated build files (for example 'index-a1b2c3d4.js') are mixed with "
            + "hand-written files (for example 'package.json'). Check the folder yourself before removing it.");
    }

    [Fact]
    public async Task Scan_warns_unverified_for_generic_output_folder_without_output_evidence()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\artifacts\release.zip", 1234);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\artifacts");
        finding.Status.Should().Be(FindingStatus.Discovered);
        finding.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        finding.Warnings.Should().ContainSingle().Which.Should().Be(
            "No build output recognized: 'release.zip' does not look like a generated file. Check the folder yourself before removing it.");
    }

    [Fact]
    public async Task Scan_suggests_recycle_for_empty_generic_output_folder_without_warning()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddDirectory(@"C:\test\root\app\out");
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());

        var result = await CreateHandler(fs, rules).ScanAsync(
            ProfileWithRoot("generic-output"),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\out");
        finding.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        finding.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_reparents_nested_candidate_when_generic_output_parent_is_dropped()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\build\BuildSample.cs", 10);
        fs.AddFile(@"C:\test\root\app\build\cache\a.tmp", 20);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());
        rules.CustomRules.Add(new CustomRule { Id = "rule-cache", Name = "Cache", RelativePathPattern = "**/cache" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root, EnabledTemplateIds = ["generic-output"] }],
            CustomRuleIds = ["rule-cache"],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Path.Should().Be(@"C:\test\root\app\build\cache");
        finding.ParentCandidatePath.Should().BeNull();
        finding.IsNested.Should().BeFalse();
    }

    [Fact]
    public async Task Scan_generic_output_parent_merges_evidence_from_nested_candidate()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\build\readme.txt", 5);
        fs.AddFile(@"C:\test\root\app\build\cache\helper.dll", 30);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(GenericOutputTemplate());
        rules.CustomRules.Add(new CustomRule { Id = "rule-cache", Name = "Cache", RelativePathPattern = "**/cache" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root, EnabledTemplateIds = ["generic-output"] }],
            CustomRuleIds = ["rule-cache"],
        };

        var result = await CreateHandler(fs, rules).ScanAsync(profile, new UserSettings(), null, null, CancellationToken.None);

        var build = result.Findings.Single(finding => finding.Path == @"C:\test\root\app\build");
        build.Warnings.Should().BeEmpty();
        build.Status.Should().Be(FindingStatus.Discovered);
        build.OutputEvidence.Should().NotBeNull();
        build.OutputEvidence!.GeneratedFileCount.Should().Be(1);
        build.OutputEvidence.GeneratedSample.Should().Be("helper.dll");
        build.SizeBytes.Should().Be(35);
        var cache = result.Findings.Single(finding => finding.Path == @"C:\test\root\app\build\cache");
        cache.ParentCandidatePath.Should().Be(@"C:\test\root\app\build");
    }

    private static async Task<CountingFileSystem> Rescan_with_rewritten_signature(string signature)
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        disk.AddFile(@"C:\test\root\app\TestResults\dump.dmp", 100);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(TestResultsTemplate());
        var indexStore = new InMemoryScanIndexStore();
        await CreateHandler(disk, rules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot(),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        indexStore.Indexes["p"] = indexStore.Indexes["p"] with { Signature = signature };
        var counter = new CountingFileSystem(disk);
        var result = await CreateHandler(counter, rules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot(),
            new UserSettings(),
            null,
            null,
            CancellationToken.None);

        result.Findings.Should().ContainSingle(finding => finding.Path == @"C:\test\root\app\TestResults");
        return counter;
    }

    [Fact]
    public async Task Scan_does_not_save_index_when_cancelled()
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        var rules = new InMemoryRuleStore();
        rules.BuiltInTemplates.Add(DotnetTemplate());
        var indexStore = new InMemoryScanIndexStore();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await CreateHandler(disk, rules, indexStore: indexStore).ScanAsync(
            ProfileWithRoot("dotnet"),
            new UserSettings(),
            null,
            null,
            cts.Token);

        result.WasCancelled.Should().BeTrue();
        indexStore.SaveCalls.Should().Be(0);
        indexStore.Indexes.Should().BeEmpty();
    }

    private static ScanWorkflowHandler CreateHandler(
        IFileSystemEnumerator fs,
        InMemoryRuleStore rules,
        FakeClock? clock = null,
        IScanIndexStore? indexStore = null,
        IScanEngine? engine = null)
    {
        return new ScanWorkflowHandler(
            rules,
            fs,
            new BroadRootAnalyzer(fs, new FakeEnvironment()),
            engine ?? new ScanEngine(fs, NullLogger<ScanWorkflowHandler>.Instance),
            clock ?? new FakeClock(),
            NullLogger<ScanWorkflowHandler>.Instance,
            indexStore);
    }

    private static Profile ProfileWithRoot(params string[] enabledTemplateIds)
    {
        return new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = Root, EnabledTemplateIds = enabledTemplateIds }],
        };
    }

    private static CleanupTemplate DotnetTemplate()
    {
        return new CleanupTemplate
        {
            Id = "dotnet",
            Name = ".NET / C#",
            CandidateDirectoryNames = ["bin", "obj"],
            MarkerPatterns = ["*.csproj", "*.vbproj", "*.fsproj", "*.vjsproj"],
            Scope = TemplateScope.DirectProjectChild,
            Warning = "bin and obj can be regenerated by building.",
            Consequence = "Rebuild the solution.",
            SuggestedDecision = CleanupDecision.Recycle,
            IsBuildArtifact = true,
            IsBuiltIn = true,
        };
    }

    private static CleanupTemplate GenericOutputTemplate()
    {
        return new CleanupTemplate
        {
            Id = "generic-output",
            Name = "Generic output folders",
            CandidateDirectoryNames = ["dist", "out", "build", "artifacts"],
            MarkerPatterns = ["*.csproj", "package.json"],
            Scope = TemplateScope.DirectProjectChild,
            SuggestedDecision = CleanupDecision.Recycle,
            IsBuildArtifact = true,
            RequiresOutputEvidence = true,
            IsBuiltIn = true,
        };
    }

    private static CleanupTemplate IdeCachesTemplate()
    {
        return new CleanupTemplate
        {
            Id = "ide-caches",
            Name = "IDE caches and test results",
            CandidateDirectoryNames = [".vs", "TestResults"],
            MarkerPatterns = ["*.csproj"],
            Scope = TemplateScope.DirectProjectChild,
            SuggestedDecision = CleanupDecision.Recycle,
            IsBuildArtifact = true,
            IsBuiltIn = true,
        };
    }

    private static CleanupTemplate TestResultsTemplate()
    {
        return new CleanupTemplate
        {
            Id = "test-results",
            Name = "Test results",
            CandidateDirectoryNames = ["TestResults"],
            MarkerPatterns = ["*.csproj"],
            Scope = TemplateScope.DirectProjectChild,
            Warning = "Test result folders may contain large crash dumps (.dmp).",
            Consequence = "The next test run recreates the folder.",
            SuggestedDecision = CleanupDecision.Recycle,
            IsBuildArtifact = true,
            IsBuiltIn = true,
        };
    }

    private static CleanupTemplate JsTemplate()
    {
        return new CleanupTemplate
        {
            Id = "javascript-typescript",
            Name = "JavaScript / TypeScript",
            CandidateDirectoryNames = ["node_modules"],
            MarkerPatterns = ["package.json"],
            Scope = TemplateScope.DirectProjectChild,
            SuggestedDecision = CleanupDecision.Recycle,
            IsBuildArtifact = true,
            IsDependencyFolder = true,
            IsBuiltIn = true,
        };
    }

    private static CleanupTemplate NuGetPackagesTemplate()
    {
        return new CleanupTemplate
        {
            Id = "nuget-packages",
            Name = "NuGet packages",
            CandidateDirectoryNames = ["packages"],
            MarkerPatterns = ["*.csproj", "*.sln", "*.slnx"],
            Scope = TemplateScope.DirectProjectChild,
            Warning = "Packages here may no longer be downloadable: old, unlisted or privately hosted packages can be gone for good.",
            Consequence = "The next restore must download every package again.",
            SuggestedDecision = CleanupDecision.Keep,
            IsBuildArtifact = false,
            IsDependencyFolder = true,
            IsBuiltIn = true,
        };
    }

    private static CleanupTemplate EclipseJavaTemplate()
    {
        return new CleanupTemplate
        {
            Id = "java-eclipse",
            Name = "Java / Eclipse",
            CandidateDirectoryNames = ["bin"],
            MarkerPatterns = [".project", ".classpath"],
            Scope = TemplateScope.DirectProjectChild,
            Consequence = "The next build recompiles the project and recreates the bin folder.",
            SuggestedDecision = CleanupDecision.Recycle,
            IsBuildArtifact = true,
            IsGeneratedOutput = true,
            IsBuiltIn = true,
        };
    }

    private static CleanupTemplate GradleTemplate()
    {
        return new CleanupTemplate
        {
            Id = "java-gradle",
            Name = "Java / Gradle",
            CandidateDirectoryNames = ["build"],
            MarkerPatterns = ["build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts"],
            Scope = TemplateScope.DirectProjectChild,
            Consequence = "The next Gradle build is slower and may re-download dependencies.",
            SuggestedDecision = CleanupDecision.Recycle,
            IsBuildArtifact = true,
            IsGeneratedOutput = true,
            IsBuiltIn = true,
        };
    }

    private static DateTime Utc(int year, int month, int day)
    {
        return new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
    }

    private sealed class CountingFileSystem : IFileSystemEnumerator
    {
        private readonly IFileSystemEnumerator _inner;
        private readonly object _lock = new();

        public CountingFileSystem(IFileSystemEnumerator inner)
        {
            _inner = inner;
        }

        public int ListDirectoryCalls { get; private set; }

        public List<string> ListedPaths { get; } = [];

        public List<string> MeasuredPaths { get; } = [];

        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public bool FileExists(string path) => _inner.FileExists(path);

        public DateTime? GetDirectoryLastWriteTimeUtc(string path) => _inner.GetDirectoryLastWriteTimeUtc(path);

        public string? ReadTextFile(string path, int maxLength) => _inner.ReadTextFile(path, maxLength);

        public DirectoryListing ListDirectory(string path)
        {
            lock (_lock)
            {
                ListDirectoryCalls++;
                ListedPaths.Add(path);
            }

            return _inner.ListDirectory(path);
        }

        public DirectoryMeasure MeasureDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken,
            IReadOnlySet<string>? excludedDirectories = null)
        {
            lock (_lock)
            {
                MeasuredPaths.Add(path);
            }

            return _inner.MeasureDirectory(path, check, cancellationToken, excludedDirectories);
        }

        public DirectoryMeasure VerifyDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken)
        {
            return _inner.VerifyDirectory(path, check, cancellationToken);
        }

        public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
        {
            return _inner.FindLargestFiles(rootPath, maxResults, cancellationToken);
        }
    }

    private sealed class FakeScanEngine : IScanEngine
    {
        private readonly Finding _finding;

        public FakeScanEngine(Finding finding)
        {
            _finding = finding;
        }

        public Task<AnalysisResult> AnalyzeAsync(
            IReadOnlyList<Finding> candidates,
            IReadOnlyDictionary<string, CleanupTemplate> templatesById,
            ProtectionLevel protectionLevel,
            int ageThresholdDays,
            DateTime nowUtc,
            IProgress<Finding>? progress,
            IProgress<ScanProgress>? scanProgress,
            int directoriesVisited,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new AnalysisResult([_finding], WasCancelled: false));
        }
    }

    private sealed class TickingFileSystem : IFileSystemEnumerator
    {
        private readonly IFileSystemEnumerator _inner;
        private readonly FakeClock _clock;
        private readonly TimeSpan _advance;
        private int _advanced;

        public TickingFileSystem(IFileSystemEnumerator inner, FakeClock clock, TimeSpan advance)
        {
            _inner = inner;
            _clock = clock;
            _advance = advance;
        }

        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public bool FileExists(string path) => _inner.FileExists(path);

        public DirectoryListing ListDirectory(string path) => _inner.ListDirectory(path);

        public DateTime? GetDirectoryLastWriteTimeUtc(string path) => _inner.GetDirectoryLastWriteTimeUtc(path);

        public string? ReadTextFile(string path, int maxLength) => _inner.ReadTextFile(path, maxLength);

        public DirectoryMeasure MeasureDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken,
            IReadOnlySet<string>? excludedDirectories = null)
        {
            if (Interlocked.Exchange(ref _advanced, 1) == 0)
            {
                _clock.UtcNow = _clock.UtcNow.Add(_advance);
            }

            return _inner.MeasureDirectory(path, check, cancellationToken, excludedDirectories);
        }

        public DirectoryMeasure VerifyDirectory(
            string path,
            ProtectedContentCheck check,
            CancellationToken cancellationToken)
        {
            return _inner.VerifyDirectory(path, check, cancellationToken);
        }

        public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
        {
            return _inner.FindLargestFiles(rootPath, maxResults, cancellationToken);
        }
    }
}
