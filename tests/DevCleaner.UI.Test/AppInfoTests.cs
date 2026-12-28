using DevCleaner.UI.Services;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class AppInfoTests
{
    [Fact]
    public void ProductName_equals_DevCleaner()
    {
        AppInfo.ProductName.Should().Be("DevCleaner");
    }

    [Fact]
    public void Version_matches_semver_pattern()
    {
        // Should match "1.2.3" or "1.2.3 (build 44)" or "0.0.0-dev"
        AppInfo.Version.Should().NotBeNullOrWhiteSpace();
        AppInfo.Version.Should().MatchRegex(@"^\d+\.\d+\.\d+");
    }

    [Fact]
    public void FullTitle_contains_product_name_and_version()
    {
        AppInfo.FullTitle.Should().StartWith("DevCleaner — Developer Cleanup Utility v");
        AppInfo.FullTitle.Should().MatchRegex(@"v\d+\.\d+\.\d+");
    }

    [Fact]
    public void RepositoryUrl_points_to_the_https_repository()
    {
        AppInfo.RepositoryUrl.Should().StartWith("https://");
    }

    [Fact]
    public void DocumentationUrl_points_to_the_https_documentation_site()
    {
        AppInfo.DocumentationUrl.Should().StartWith("https://");
    }
}
