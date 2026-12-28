using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class OutputEvidencePolicyTests
{
    [Theory]
    [InlineData("app.dll")]
    [InlineData("app.PDB")]
    [InlineData("main.o")]
    [InlineData("module.pyc")]
    [InlineData("app.wasm")]
    [InlineData("CMakeCache.txt")]
    [InlineData("build.ninja")]
    [InlineData("styles.min.css")]
    [InlineData("game.bundle.js")]
    [InlineData("app.bundle.css")]
    [InlineData("index-a1b2c3d4.js")]
    [InlineData("app.3f9a2b1c.css")]
    [InlineData("chunk-3VXGUNJR.js")]
    [InlineData("main-3VXGUNJR.js")]
    [InlineData("styles-2Z4XQ5RC.css")]
    [InlineData("index-BX3k1z0H.js")]
    public void ClassifyFile_recognizes_generated_output(string name)
    {
        OutputEvidencePolicy.ClassifyFile(name).Should().Be(ContentEvidenceKind.Generated);
    }

    [Theory]
    [InlineData("Program.cs")]
    [InlineData("App.csproj")]
    [InlineData("Solution.sln")]
    [InlineData("package.json")]
    [InlineData("Cargo.toml")]
    [InlineData("requirements.txt")]
    [InlineData("CMakeLists.txt")]
    public void ClassifyFile_recognizes_hand_authored_files(string name)
    {
        OutputEvidencePolicy.ClassifyFile(name).Should().Be(ContentEvidenceKind.Authored);
    }

    [Theory]
    [InlineData("release.zip")]
    [InlineData("README.md")]
    [InlineData("data.csv")]
    [InlineData("bundle.js")]
    [InlineData("styles.css")]
    [InlineData("MAIN.js")]
    [InlineData("backup-2024-12-01.js")]
    public void ClassifyFile_treats_everything_else_as_other(string name)
    {
        OutputEvidencePolicy.ClassifyFile(name).Should().Be(ContentEvidenceKind.Other);
    }

    [Fact]
    public void ClassifyFile_does_not_treat_generated_tool_files_as_authored()
    {
        OutputEvidencePolicy.ClassifyFile("App.AssemblyInfo.cs").Should().NotBe(ContentEvidenceKind.Authored);
        OutputEvidencePolicy.ClassifyFile("App.csproj.nuget.g.props").Should().NotBe(ContentEvidenceKind.Authored);
    }

    [Fact]
    public void ClassifyFile_rejects_empty_names()
    {
        Action act = () => OutputEvidencePolicy.ClassifyFile(string.Empty);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Classify_verdict_reflects_evidence_mix()
    {
        OutputEvidencePolicy.Classify(OutputEvidence.Empty).Should().Be(OutputEvidenceVerdict.NoFiles);
        OutputEvidencePolicy.Classify(new OutputEvidence { GeneratedFileCount = 1 }).Should().Be(OutputEvidenceVerdict.Output);
        OutputEvidencePolicy.Classify(new OutputEvidence { GeneratedFileCount = 1, OtherFileCount = 2 })
            .Should().Be(OutputEvidenceVerdict.Output);
        OutputEvidencePolicy.Classify(new OutputEvidence { AuthoredFileCount = 1 }).Should().Be(OutputEvidenceVerdict.AuthoredOnly);
        OutputEvidencePolicy.Classify(new OutputEvidence { GeneratedFileCount = 1, AuthoredFileCount = 1 })
            .Should().Be(OutputEvidenceVerdict.Mixed);
        OutputEvidencePolicy.Classify(new OutputEvidence { OtherFileCount = 1 }).Should().Be(OutputEvidenceVerdict.Unclassified);
    }

    [Fact]
    public void Classify_treats_other_files_as_output_when_build_configuration_declares_the_folder()
    {
        OutputEvidencePolicy.Classify(new OutputEvidence { OtherFileCount = 3, DeclaredByConfig = "rollup.config.js" })
            .Should().Be(OutputEvidenceVerdict.Output);
        OutputEvidencePolicy.Classify(new OutputEvidence
            {
                AuthoredFileCount = 1,
                OtherFileCount = 1,
                DeclaredByConfig = "rollup.config.js",
            })
            .Should().Be(OutputEvidenceVerdict.AuthoredOnly);
        OutputEvidencePolicy.Classify(new OutputEvidence
            {
                GeneratedFileCount = 1,
                AuthoredFileCount = 1,
                DeclaredByConfig = "rollup.config.js",
            })
            .Should().Be(OutputEvidenceVerdict.Mixed);
    }
}
