using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class SafetyPolicyTests
{
    [Theory]
    [InlineData(@"C:\test\root", true)]
    [InlineData(@"\\server\share\sub", true)]
    [InlineData(@"C:\", false)]
    [InlineData(@"\\server\share", false)]
    [InlineData(@"test\root", false)]
    [InlineData("", false)]
    public void RootGuard_configured_root_must_be_absolute_and_not_a_filesystem_root(string path, bool expected)
    {
        RootGuard.IsSafeConfiguredRoot(path).Should().Be(expected);
    }

    [Fact]
    public void RootGuard_cleanup_target_must_be_strictly_inside_the_root()
    {
        RootGuard.IsSafeCleanupTarget(@"C:\test\root\bin", @"C:\test\root").Should().BeTrue();
        RootGuard.IsSafeCleanupTarget(@"C:\test\root", @"C:\test\root").Should().BeFalse();
        RootGuard.IsSafeCleanupTarget(@"C:\test\other\bin", @"C:\test\root").Should().BeFalse();
        RootGuard.IsSafeCleanupTarget(@"C:\", @"C:\test\root").Should().BeFalse();
    }

    [Theory]
    [InlineData(@"relative\bin", @"C:\test\root", "Candidate path is not an absolute path.")]
    [InlineData("", @"C:\test\root", "Candidate path is not an absolute path.")]
    [InlineData(@"C:\", @"C:\test\root", "Refusing to act on a filesystem root.")]
    [InlineData(@"C:\test\root\bin", "relative", "Configured root is not an absolute path.")]
    [InlineData(@"C:\test\root\bin", @"C:\", "Refusing to act on a filesystem root.")]
    [InlineData(@"C:\test\root", @"C:\test\root", "Refusing to act on a configured root itself.")]
    [InlineData(@"C:\test\other\bin", @"C:\test\root", @"Candidate is outside the configured root 'C:\test\root'.")]
    public void RootGuard_explains_unsafe_targets(string candidate, string root, string expected)
    {
        RootGuard.GetUnsafeTargetReason(candidate, root).Should().Be(expected);
    }

    [Fact]
    public void RootGuard_returns_null_for_safe_target()
    {
        RootGuard.GetUnsafeTargetReason(@"C:\test\root\bin", @"C:\test\root").Should().BeNull();
    }

    [Fact]
    public void ProtectedContentPolicy_describes_protected_directories()
    {
        ProtectedContentPolicy.DescribeProtectedDirectory(".git").Should().Be("version-control metadata '.git'");
        ProtectedContentPolicy.DescribeProtectedDirectory("bin").Should().BeNull();
        ProtectedContentPolicy.VersionControlNames.Should().Contain([".git", ".hg", ".svn"]);
    }

    [Theory]
    [InlineData("App.csproj", false, "project/solution file 'App.csproj'")]
    [InlineData("App.slnx", false, "project/solution file 'App.slnx'")]
    [InlineData("Directory.props", true, "project/solution file 'Directory.props'")]
    [InlineData("Directory.props", false, null)]
    [InlineData("Directory.Build.targets", true, "project/solution file 'Directory.Build.targets'")]
    [InlineData("Microsoft.CSharp.Core.targets", true, "project/solution file 'Microsoft.CSharp.Core.targets'")]
    [InlineData("Microsoft.CSharp.Core.targets", false, null)]
    [InlineData("App.csproj.nuget.g.props", true, null)]
    [InlineData("App.csproj.nuget.g.targets", true, null)]
    [InlineData("App.csproj.NUGET.G.PROPS", false, null)]
    [InlineData("App.AssemblyInfo.cs", true, null)]
    [InlineData(".NETCoreApp,Version=v11.0.AssemblyAttributes.cs", true, null)]
    [InlineData("App.GlobalUsings.g.cs", true, null)]
    [InlineData("GitVersionInformation.g.cs", true, null)]
    [InlineData("TemporaryGeneratedFile_036C0B5B.cs", true, null)]
    [InlineData("AssemblyInfo.cs", true, "source file 'AssemblyInfo.cs'")]
    [InlineData("Program.cs", true, "source file 'Program.cs'")]
    [InlineData("Program.cs", false, null)]
    [InlineData("index.js", true, null)]
    [InlineData("readme.txt", true, null)]
    [InlineData(".git", false, "version-control metadata '.git'")]
    [InlineData("Makefile", true, null)]
    public void ProtectedContentPolicy_describes_protected_files(string name, bool checkSource, string? expected)
    {
        ProtectedContentPolicy.DescribeProtectedFile(name, checkSource).Should().Be(expected);
    }

    [Theory]
    [InlineData("App.csproj", "project/solution file 'App.csproj'")]
    [InlineData("Some.Package.props", null)]
    [InlineData("Some.Package.targets", null)]
    [InlineData("index.js", null)]
    [InlineData(".git", "version-control metadata '.git'")]
    public void ProtectedContentPolicy_dependency_folder_treats_package_msbuild_files_as_package_content(
        string name,
        string? expected)
    {
        ProtectedContentPolicy.DescribeProtectedFile(name, ProtectedContentCheck.DependencyFolder).Should().Be(expected);
    }

    [Theory]
    [InlineData("App.csproj", null)]
    [InlineData("Directory.Build.props", null)]
    [InlineData("App.csproj.nuget.g.props", null)]
    [InlineData("Program.cs", null)]
    [InlineData(".git", "version-control metadata '.git'")]
    [InlineData(".hg", "version-control metadata '.hg'")]
    [InlineData(".svn", "version-control metadata '.svn'")]
    public void ProtectedContentPolicy_generated_output_protects_only_version_control_metadata(
        string name,
        string? expected)
    {
        ProtectedContentPolicy.DescribeProtectedFile(name, ProtectedContentCheck.GeneratedOutput).Should().Be(expected);
    }

    [Fact]
    public void ProtectedContentPolicy_check_for_uses_generated_output_only_for_confirmed_findings()
    {
        var confirmed = Candidate() with { IsGeneratedOutput = true, IsConfirmed = true };
        var unconfirmed = Candidate() with { IsGeneratedOutput = true, IsConfirmed = false };
        var dependency = Candidate() with { IsDependencyFolder = true, IsConfirmed = true };
        var plain = Candidate() with { IsConfirmed = true };

        ProtectedContentPolicy.CheckFor(confirmed).Should().Be(ProtectedContentCheck.GeneratedOutput);
        ProtectedContentPolicy.CheckFor(unconfirmed).Should().Be(ProtectedContentCheck.Full);
        ProtectedContentPolicy.CheckFor(dependency, ProtectionLevel.Paranoid).Should().Be(ProtectedContentCheck.DependencyFolder);
        ProtectedContentPolicy.CheckFor(plain).Should().Be(ProtectedContentCheck.Full);
    }

    [Theory]
    [InlineData("fullbench-dll.sln", null)]
    [InlineData("App.slnx", null)]
    [InlineData("App.csproj", null)]
    [InlineData("Directory.Build.props", null)]
    [InlineData("index.js", null)]
    [InlineData(".git", "version-control metadata '.git'")]
    [InlineData(".svn", "version-control metadata '.svn'")]
    public void ProtectedContentPolicy_package_content_protects_only_version_control_metadata(
        string name,
        string? expected)
    {
        ProtectedContentPolicy.DescribeProtectedFile(name, ProtectedContentCheck.PackageContent).Should().Be(expected);
    }

    [Fact]
    public void ProtectedContentPolicy_check_for_balanced_level_relaxes_confirmed_dependency_folders_only()
    {
        var dependency = Candidate() with { IsDependencyFolder = true, IsConfirmed = true };
        var unconfirmed = Candidate() with { IsDependencyFolder = true, IsConfirmed = false };
        var generated = Candidate() with { IsGeneratedOutput = true, IsConfirmed = true };
        var plain = Candidate() with { IsConfirmed = true };

        ProtectedContentPolicy.CheckFor(dependency, ProtectionLevel.Paranoid).Should().Be(ProtectedContentCheck.DependencyFolder);
        ProtectedContentPolicy.CheckFor(dependency).Should().Be(ProtectedContentCheck.PackageContent);
        ProtectedContentPolicy.CheckFor(dependency, ProtectionLevel.Balanced).Should().Be(ProtectedContentCheck.PackageContent);
        ProtectedContentPolicy.CheckFor(unconfirmed, ProtectionLevel.Balanced).Should().Be(ProtectedContentCheck.DependencyFolder);
        ProtectedContentPolicy.CheckFor(generated, ProtectionLevel.Balanced).Should().Be(ProtectedContentCheck.GeneratedOutput);
        ProtectedContentPolicy.CheckFor(plain, ProtectionLevel.Balanced).Should().Be(ProtectedContentCheck.Full);
    }

    private static Finding Candidate()
    {
        return new Finding
        {
            Path = @"C:\test\root\app\bin",
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
        };
    }

    [Fact]
    public void ExclusionMatcher_matches_absolute_exclusions_and_below()
    {
        string[] exclusions = [@"C:\test\root\keep"];
        ExclusionMatcher.IsExcluded(@"C:\test\root\keep", @"C:\test\root", exclusions).Should().BeTrue();
        ExclusionMatcher.IsExcluded(@"C:\test\root\keep\sub", @"C:\test\root", exclusions).Should().BeTrue();
        ExclusionMatcher.IsExcluded("c:/test/root/keep/sub", @"C:\test\root", exclusions).Should().BeTrue();
        ExclusionMatcher.IsExcluded(@"C:\test\root\keep2", @"C:\test\root", exclusions).Should().BeFalse();
        ExclusionMatcher.IsExcluded(@"C:\test\root\other", @"C:\test\root", exclusions).Should().BeFalse();
    }

    [Fact]
    public void ExclusionMatcher_matches_relative_patterns()
    {
        string[] exclusions = ["**/bin", "build"];
        ExclusionMatcher.IsExcluded(@"C:\test\root\src\app\bin", @"C:\test\root", exclusions).Should().BeTrue();
        ExclusionMatcher.IsExcluded(@"C:\test\root\bin", @"C:\test\root", exclusions).Should().BeTrue();
        ExclusionMatcher.IsExcluded(@"C:\test\root\build", @"C:\test\root", exclusions).Should().BeTrue();
        ExclusionMatcher.IsExcluded(@"C:\test\root\app\build", @"C:\test\root", exclusions).Should().BeFalse();
        ExclusionMatcher.IsExcluded(@"C:\test\root\src\binx", @"C:\test\root", exclusions).Should().BeFalse();
    }

    [Fact]
    public void ExclusionMatcher_always_excludes_the_archive_directory()
    {
        ExclusionMatcher.IsExcluded(@"C:\test\root\archive", @"C:\test\root", [], @"C:\test\root\archive").Should().BeTrue();
        ExclusionMatcher.IsExcluded(@"C:\test\root\archive\sub", @"C:\test\root", [], @"C:\test\root\archive").Should().BeTrue();
        ExclusionMatcher.IsExcluded(@"C:\test\root\other", @"C:\test\root", [], @"C:\test\root\archive").Should().BeFalse();
        ExclusionMatcher.IsExcluded(@"C:\test\root\archive", @"C:\test\root", [], null).Should().BeFalse();
    }

    [Fact]
    public void ExclusionMatcher_ignores_empty_paths_and_entries()
    {
        ExclusionMatcher.IsExcluded("", @"C:\test\root", ["**"]).Should().BeFalse();
        ExclusionMatcher.IsExcluded(@"C:\test\root\bin", "", ["**"]).Should().BeFalse();
        ExclusionMatcher.IsExcluded(@"C:\test\root\bin", @"C:\test\root", ["", "   "]).Should().BeFalse();
    }

    [Theory]
    [InlineData(@"C:\test", true)]
    [InlineData("C:/test", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData("bin", false)]
    [InlineData("C:", false)]
    public void ExclusionMatcher_classifies_absolute_entries(string entry, bool expected)
    {
        ExclusionMatcher.IsAbsoluteEntry(entry).Should().Be(expected);
    }
}
