using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class VendoredPackagePolicyTests
{
    [Theory]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\wwwroot\plugins\ionicons")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\wwwroot\lib\jquery")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\node_modules\pkg")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\vendor\lib")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\third_party\lib")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\public\assets\lib")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\WWWROOT\Plugins\Ionicons")]
    public void IsVendoredLocation_recognizes_packages_in_vendored_locations(string projectPath, string packagePath)
    {
        VendoredPackagePolicy.IsVendoredLocation(projectPath, packagePath).Should().BeTrue();
    }

    [Theory]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\ClientApp")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\plugins\my-plugin")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\libs\ui")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\src\web\client")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app\wwwroot2\lib")]
    [InlineData(@"C:\test\root\app", @"C:\test\root\app")]
    [InlineData(@"C:\test\root\app", @"C:\test\other\wwwroot\lib")]
    [InlineData(@"", @"C:\test\root\app\wwwroot\lib")]
    public void IsVendoredLocation_ignores_other_packages(string projectPath, string packagePath)
    {
        VendoredPackagePolicy.IsVendoredLocation(projectPath, packagePath).Should().BeFalse();
    }
}
