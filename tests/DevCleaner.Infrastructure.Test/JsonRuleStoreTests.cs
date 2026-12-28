using System.IO;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class JsonRuleStoreTests
{
    private static readonly string[] BuiltInIds =
    [
        "dotnet",
        "javascript-typescript",
        "python",
        "rust",
        "java-maven",
        "java-gradle",
        "java-eclipse",
        "java-intellij",
        "nextjs",
        "nuxt",
        "svelte-kit",
        "angular",
        "vite",
        "vue-cli",
        "astro",
        "docusaurus",
        "gatsby",
        "turbo",
        "parcel",
        "jekyll",
        "mkdocs",
        "sphinx",
        "expo",
        "flutter",
        "swiftpm",
        "scala-sbt",
        "clojure",
        "haskell-stack",
        "haskell-cabal",
        "ocaml-dune",
        "elixir-mix",
        "erlang-rebar",
        "zig",
        "unreal",
        "godot",
        "terraform",
        "aws-cdk",
        "serverless",
        "firebase",
        "netlify",
        "wrangler",
        "cpp",
        "python-venv",
        "generic-output",
        "test-results",
        "nuget-packages",
        "gradle-cache",
        "php-composer",
        "go-vendor",
    ];

    [Fact]
    public void LoadBuiltInTemplates_returns_all_embedded_templates_as_built_in()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);

        var templates = store.LoadBuiltInTemplates();

        templates.Select(template => template.Id).Should().Equal(BuiltInIds);
        templates.Should().OnlyContain(template => template.IsBuiltIn);
        templates.Should().OnlyContain(template => template.Name.Length > 0);
    }

    [Fact]
    public void Built_in_templates_carry_expected_rules()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);

        var dotnet = store.LoadBuiltInTemplates().Single(template => template.Id == "dotnet");
        dotnet.Name.Should().Be(".NET / C#");
        dotnet.CandidateDirectoryNames.Should().Equal("bin", "obj");
        dotnet.MarkerPatterns.Should().Equal("*.csproj", "*.vbproj", "*.fsproj", "*.vjsproj");
        dotnet.Scope.Should().Be(TemplateScope.DirectProjectChild);
        dotnet.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        dotnet.IsBuildArtifact.Should().BeTrue();
        dotnet.IsDependencyFolder.Should().BeFalse();
        dotnet.IsGeneratedOutput.Should().BeTrue();
        dotnet.RequiresOutputEvidence.Should().BeFalse();
        dotnet.Warning.Should().BeEmpty();
        dotnet.Consequence.Should().NotBeNullOrWhiteSpace();

        var js = store.LoadBuiltInTemplates().Single(template => template.Id == "javascript-typescript");
        js.CandidateDirectoryNames.Should().Equal("node_modules");
        js.MarkerPatterns.Should().Equal("package.json");
        js.IsDependencyFolder.Should().BeTrue();

        var javaEclipse = store.LoadBuiltInTemplates().Single(template => template.Id == "java-eclipse");
        javaEclipse.CandidateDirectoryNames.Should().Equal("bin");
        javaEclipse.MarkerPatterns.Should().Equal(".project", ".classpath");
        javaEclipse.Scope.Should().Be(TemplateScope.DirectProjectChild);
        javaEclipse.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        javaEclipse.IsBuildArtifact.Should().BeTrue();
        javaEclipse.IsDependencyFolder.Should().BeFalse();
        javaEclipse.IsGeneratedOutput.Should().BeTrue();
        javaEclipse.Warning.Should().BeEmpty();
        javaEclipse.Consequence.Should().NotBeNullOrWhiteSpace();

        var cpp = store.LoadBuiltInTemplates().Single(template => template.Id == "cpp");
        cpp.CandidateDirectoryNames.Should().Equal(
            "build", "out", "cmake-build-debug", "cmake-build-release", "cmake-build-relwithdebinfo", "cmake-build-minsizerel");
        cpp.MarkerPatterns.Should().Equal("CMakeLists.txt", "Makefile", "meson.build");
        cpp.Scope.Should().Be(TemplateScope.DescendantsWithinProject);
        cpp.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        cpp.IsBuildArtifact.Should().BeTrue();
        cpp.IsGeneratedOutput.Should().BeTrue();
        cpp.Warning.Should().BeEmpty();
        cpp.Consequence.Should().NotBeNullOrWhiteSpace();

        var generic = store.LoadBuiltInTemplates().Single(template => template.Id == "generic-output");
        generic.CandidateDirectoryNames.Should().Equal("dist", "out", "build", "artifacts");
        generic.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        generic.IsBuildArtifact.Should().BeTrue();
        generic.RequiresOutputEvidence.Should().BeTrue();

        var testResults = store.LoadBuiltInTemplates().Single(template => template.Id == "test-results");
        testResults.CandidateDirectoryNames.Should().Equal("TestResults");
        testResults.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        testResults.IsBuildArtifact.Should().BeTrue();
        testResults.Warning.Should().BeEmpty();
        testResults.Description.Should().Contain("crash dumps");
        testResults.Consequence.Should().Contain("past test results are lost");
        store.LoadBuiltInTemplates()
            .SelectMany(template => template.CandidateDirectoryNames)
            .Should().NotContain(".vs");

        var python = store.LoadBuiltInTemplates().Single(template => template.Id == "python");
        python.Scope.Should().Be(TemplateScope.DescendantsWithinProject);
        python.CandidateDirectoryNames.Should().Equal("__pycache__", ".pytest_cache", ".mypy_cache", ".ruff_cache");
        python.IsGeneratedOutput.Should().BeTrue();

        var rust = store.LoadBuiltInTemplates().Single(template => template.Id == "rust");
        rust.IsGeneratedOutput.Should().BeTrue();

        var javaMaven = store.LoadBuiltInTemplates().Single(template => template.Id == "java-maven");
        javaMaven.IsGeneratedOutput.Should().BeTrue();

        var javaGradle = store.LoadBuiltInTemplates().Single(template => template.Id == "java-gradle");
        javaGradle.CandidateDirectoryNames.Should().Equal("build");
        javaGradle.MarkerPatterns.Should().Equal("build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts");
        javaGradle.IsGeneratedOutput.Should().BeTrue();

        var vite = store.LoadBuiltInTemplates().Single(template => template.Id == "vite");
        vite.CandidateDirectoryNames.Should().Equal("dist");
        vite.MarkerPatterns.Should().Contain("vite.config.ts");
        vite.Scope.Should().Be(TemplateScope.DirectProjectChild);
        vite.IsGeneratedOutput.Should().BeTrue();

        var vueCli = store.LoadBuiltInTemplates().Single(template => template.Id == "vue-cli");
        vueCli.CandidateDirectoryNames.Should().Equal("dist");
        vueCli.MarkerPatterns.Should().Contain("vue.config.js");
        vueCli.Scope.Should().Be(TemplateScope.DirectProjectChild);
        vueCli.IsGeneratedOutput.Should().BeTrue();

        var flutter = store.LoadBuiltInTemplates().Single(template => template.Id == "flutter");
        flutter.CandidateDirectoryNames.Should().Equal(".dart_tool", "build");
        flutter.MarkerPatterns.Should().Equal("pubspec.yaml", "pubspec.yml");
        flutter.IsGeneratedOutput.Should().BeTrue();

        var terraform = store.LoadBuiltInTemplates().Single(template => template.Id == "terraform");
        terraform.CandidateDirectoryNames.Should().Equal(".terraform");
        terraform.MarkerPatterns.Should().Equal("*.tf", "*.tf.json");
        terraform.Warning.Should().BeEmpty();
        terraform.Consequence.Should().Contain("network access");

        var php = store.LoadBuiltInTemplates().Single(template => template.Id == "php-composer");
        php.MarkerPatterns.Should().Equal("composer.json");
        php.IsDependencyFolder.Should().BeTrue();
    
        var nugetPackages = store.LoadBuiltInTemplates().Single(template => template.Id == "nuget-packages");
        nugetPackages.CandidateDirectoryNames.Should().Equal("packages");
        nugetPackages.MarkerPatterns.Should().Equal("*.csproj", "*.sln", "*.slnx");
        nugetPackages.Scope.Should().Be(TemplateScope.DirectProjectChild);
        nugetPackages.SuggestedDecision.Should().Be(CleanupDecision.Keep);
        nugetPackages.IsBuildArtifact.Should().BeFalse();
        nugetPackages.IsDependencyFolder.Should().BeTrue();
        nugetPackages.IsGeneratedOutput.Should().BeFalse();
        nugetPackages.Warning.Should().BeEmpty();
        nugetPackages.Description.Should().Contain("downloadable");
        nugetPackages.Consequence.Should().Contain("Verify every package can be restored");
        nugetPackages.Consequence.Should().NotBeNullOrWhiteSpace();
    
        var gradleCache = store.LoadBuiltInTemplates().Single(template => template.Id == "gradle-cache");
        gradleCache.CandidateDirectoryNames.Should().Equal(".gradle");
        gradleCache.MarkerPatterns.Should().Equal("build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts");
        gradleCache.Scope.Should().Be(TemplateScope.DirectProjectChild);
        gradleCache.SuggestedDecision.Should().Be(CleanupDecision.Recycle);
        gradleCache.IsBuildArtifact.Should().BeTrue();
        gradleCache.IsDependencyFolder.Should().BeFalse();
        gradleCache.IsGeneratedOutput.Should().BeTrue();
        gradleCache.Warning.Should().BeEmpty();
    }

    [Fact]
    public void Built_in_templates_are_auto_detected_and_declare_candidates_and_markers()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var templates = store.LoadBuiltInTemplates();

        templates.Should().OnlyContain(template => template.IsAutoDetected);
        templates.Should().OnlyContain(template => template.MarkerPatterns.Count > 0);
        templates.Should().OnlyContain(template => template.Consequence.Length > 0);
        templates.Should().OnlyContain(template => template.CandidateDirectoryNames.Count > 0);
        templates.Select(template => template.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Built_in_templates_carry_no_static_warning()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var templates = store.LoadBuiltInTemplates();

        templates.Should().OnlyContain(template =>
            template.Warning.Length == 0
            && template.Description.Length > 0
            && template.Consequence.Length > 0);
    }

    [Fact]
    public void LoadUserTemplates_and_LoadCustomRules_return_empty_when_directories_are_missing()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);

        store.LoadUserTemplates().Should().BeEmpty();
        store.LoadCustomRules().Should().BeEmpty();
    }

    [Fact]
    public void SaveUserTemplate_forces_is_built_in_false_and_round_trips()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var template = new CleanupTemplate
        {
            Id = "user-1",
            Name = "My template",
            Description = "Description.",
            CandidateDirectoryNames = ["cache"],
            MarkerPatterns = ["custom.marker"],
            Scope = TemplateScope.DescendantsWithinProject,
            ExcludedNames = ["keep"],
            Warning = "Warning.",
            Consequence = "Consequence.",
            SuggestedDecision = CleanupDecision.Archive,
            IsBuildArtifact = false,
            IsDependencyFolder = true,
            RequiresOutputEvidence = true,
            IsBuiltIn = true,
        };

        store.SaveUserTemplate(template);

        var path = Path.Combine(temp.Combine("templates"), "user-1.json");
        File.Exists(path).Should().BeTrue();
        File.ReadAllText(path).Should().Contain("\"isBuiltIn\": false");
        var loaded = store.LoadUserTemplates().Should().ContainSingle().Subject;
        loaded.IsBuiltIn.Should().BeFalse();
        loaded.Should().BeEquivalentTo(template with { IsBuiltIn = false });
    }

    [Fact]
    public void User_template_file_name_is_sanitized_and_deleted_by_identifier()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var template = new CleanupTemplate
        {
            Id = "user:bad/name",
            Name = "My template",
            CandidateDirectoryNames = ["cache"],
        };

        store.SaveUserTemplate(template);

        var directory = temp.Combine("templates");
        File.Exists(Path.Combine(directory, "user_bad_name.json")).Should().BeTrue();
        store.LoadUserTemplates().Should().ContainSingle().Which.Id.Should().Be("user:bad/name");

        store.DeleteUserTemplate(template.Id);
        store.DeleteUserTemplate(template.Id);
        store.LoadUserTemplates().Should().BeEmpty();
    }

    [Fact]
    public void LoadUserTemplates_ignores_malformed_files_and_orders_by_file_name()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("templates");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "bad.json"), "{ broken");
        var store = CreateStore(temp);
        store.SaveUserTemplate(new CleanupTemplate { Id = "user-b", Name = "B", CandidateDirectoryNames = ["b"] });
        store.SaveUserTemplate(new CleanupTemplate { Id = "user-a", Name = "A", CandidateDirectoryNames = ["a"] });

        store.LoadUserTemplates().Select(template => template.Id).Should().Equal("user-a", "user-b");
    }

    [Fact]
    public void SaveCustomRule_round_trips_and_serializes_enum_names()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var rule = new CustomRule
        {
            Id = "rule-1",
            Name = "Cache rule",
            Description = "Matches cache folders.",
            DirectoryName = "cache",
            RequiredProjectMarkers = ["package.json"],
            Scope = TemplateScope.DescendantsWithinProject,
            ExcludedPaths = ["keep/cache", @"C:\test\root\other"],
            ExcludedNames = ["node_modules"],
            Warning = "Cache may be expensive to rebuild.",
        };

        store.SaveCustomRule(rule);

        var path = Path.Combine(temp.Combine("rules"), "rule-1.json");
        File.Exists(path).Should().BeTrue();
        var text = File.ReadAllText(path);
        text.Should().Contain("\"scope\": \"DescendantsWithinProject\"");
        text.Should().Contain("\"requiredProjectMarkers\"");
        store.LoadCustomRules().Should().ContainSingle().Which.Should().BeEquivalentTo(rule);
    }

    [Fact]
    public void Custom_rule_file_name_is_sanitized_and_deleted_by_identifier()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);
        var rule = new CustomRule { Id = "rule:bad/name", Name = "Rule", RelativePathPattern = "**/cache" };

        store.SaveCustomRule(rule);

        File.Exists(Path.Combine(temp.Combine("rules"), "rule_bad_name.json")).Should().BeTrue();
        store.LoadCustomRules().Should().ContainSingle().Which.Id.Should().Be("rule:bad/name");

        store.DeleteCustomRule(rule.Id);
        store.DeleteCustomRule(rule.Id);
        store.LoadCustomRules().Should().BeEmpty();
    }

    [Fact]
    public void Save_methods_reject_null_items()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp);

        Action saveTemplate = () => store.SaveUserTemplate(null!);
        Action saveRule = () => store.SaveCustomRule(null!);

        saveTemplate.Should().Throw<ArgumentNullException>();
        saveRule.Should().Throw<ArgumentNullException>();
    }

    private static JsonRuleStore CreateStore(TempDirectory temp)
    {
        return new JsonRuleStore(temp.Combine("templates"), temp.Combine("rules"), NullLogger.Instance);
    }
}
