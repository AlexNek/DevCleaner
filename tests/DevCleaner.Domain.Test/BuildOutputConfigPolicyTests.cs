using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class BuildOutputConfigPolicyTests
{
    [Theory]
    [InlineData("package.json")]
    [InlineData("tsconfig.json")]
    [InlineData("angular.json")]
    [InlineData("rollup.config.js")]
    [InlineData("rollup.config.mjs")]
    [InlineData("vite.config.ts")]
    [InlineData("vue.config.js")]
    [InlineData("webpack.config.cjs")]
    [InlineData("next.config.mjs")]
    [InlineData("ROLLUP.CONFIG.JS")]
    public void IsBuildConfigFile_recognizes_project_build_configurations(string name)
    {
        BuildOutputConfigPolicy.IsBuildConfigFile(name).Should().BeTrue();
    }

    [Theory]
    [InlineData("index.js")]
    [InlineData("rollup.config.json")]
    [InlineData("rollup.config.jsx")]
    [InlineData("tsconfig.build.json")]
    [InlineData("package-lock.json")]
    [InlineData("Program.cs")]
    [InlineData("")]
    public void IsBuildConfigFile_ignores_other_files(string name)
    {
        BuildOutputConfigPolicy.IsBuildConfigFile(name).Should().BeFalse();
    }

    [Fact]
    public void DeclaresOutputFolder_reads_rollup_output_directory()
    {
        const string config = "export default { input: 'src/index.ts', output: { dir: \"dist\", chunkFileNames: \"[name].js\", format: \"es\" } };";

        BuildOutputConfigPolicy.DeclaresOutputFolder("rollup.config.js", config, "dist").Should().BeTrue();
        BuildOutputConfigPolicy.DeclaresOutputFolder("rollup.config.js", config, "build").Should().BeFalse();
        BuildOutputConfigPolicy.DeclaresOutputFolder(
                "rollup.config.js",
                config.Replace("dir: \"dist\"", "dir: \"./DIST/\""),
                "dist")
            .Should().BeTrue();
        BuildOutputConfigPolicy.DeclaresOutputFolder("rollup.config.js", "output: { file: 'dist/bundle.js' }", "dist")
            .Should().BeTrue();
    }

    [Fact]
    public void DeclaresOutputFolder_reads_vite_and_tsconfig_output_settings()
    {
        BuildOutputConfigPolicy.DeclaresOutputFolder(
                "vite.config.ts",
                "export default { build: { outDir: 'dist' } };",
                "dist")
            .Should().BeTrue();
        BuildOutputConfigPolicy.DeclaresOutputFolder(
                "tsconfig.json",
                "{ \"compilerOptions\": { \"outDir\": \"./dist\" } }",
                "dist")
            .Should().BeTrue();
        BuildOutputConfigPolicy.DeclaresOutputFolder(
                "tsconfig.json",
                "{ \"compilerOptions\": { \"outDir\": \"./out\" } }",
                "dist")
            .Should().BeFalse();
    }

    [Fact]
    public void DeclaresOutputFolder_reads_angular_output_path()
    {
        const string config = "{ \"projects\": { \"app\": { \"architect\": { \"build\": { \"options\": { \"outputPath\": \"dist/my-app\" } } } } } }";

        BuildOutputConfigPolicy.DeclaresOutputFolder("angular.json", config, "dist").Should().BeTrue();
        BuildOutputConfigPolicy.DeclaresOutputFolder("angular.json", config, "out").Should().BeFalse();
    }

    [Fact]
    public void DeclaresOutputFolder_reads_package_json_script_flags()
    {
        const string esbuild = "{ \"scripts\": { \"bundle\": \"esbuild src/app.ts --outdir=dist --bundle\" } }";

        BuildOutputConfigPolicy.DeclaresOutputFolder("package.json", esbuild, "dist").Should().BeTrue();
        BuildOutputConfigPolicy.DeclaresOutputFolder("package.json", esbuild, "out").Should().BeFalse();
        BuildOutputConfigPolicy.DeclaresOutputFolder(
                "package.json",
                "{ \"scripts\": { \"bundle\": \"tool --out-dir dist\" } }",
                "dist")
            .Should().BeTrue();
        BuildOutputConfigPolicy.DeclaresOutputFolder("package.json", "{ \"scripts\": { \"build\": \"tsc\" } }", "dist")
            .Should().BeFalse();
        BuildOutputConfigPolicy.DeclaresOutputFolder("package.json", "{ \"dir\": \"dist\" }", "dist")
            .Should().BeFalse();
    }

    [Fact]
    public void DeclaresOutputFolder_reads_webpack_output_path()
    {
        const string config = "module.exports = { output: { path: path.resolve(__dirname, 'dist'), filename: 'bundle.js' } };";

        BuildOutputConfigPolicy.DeclaresOutputFolder("webpack.config.js", config, "dist").Should().BeTrue();
        BuildOutputConfigPolicy.DeclaresOutputFolder("webpack.config.js", config, "out").Should().BeFalse();
    }

    [Theory]
    [InlineData("../dist")]
    [InlineData("C:\\\\dist")]
    [InlineData("/dist")]
    [InlineData("dist/../other")]
    [InlineData("")]
    public void DeclaresOutputFolder_rejects_paths_outside_the_project(string value)
    {
        var config = $"output: {{ dir: '{value}' }}";

        BuildOutputConfigPolicy.DeclaresOutputFolder("rollup.config.js", config, "dist").Should().BeFalse();
    }
}
