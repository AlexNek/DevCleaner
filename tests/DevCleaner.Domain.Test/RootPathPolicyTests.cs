using FluentAssertions;
using Xunit;

namespace DevCleaner.Domain.Test;

public sealed class RootPathPolicyTests
{
    [Fact]
    public void CollapseNested_keeps_broader_roots_in_order_and_reports_dropped_paths()
    {
        var roots = new List<RootConfiguration>
        {
            new() { Path = @"C:\test\root\src\deep" },
            new() { Path = @"C:\test\other" },
            new() { Path = @"C:\test\root" },
            new() { Path = @"C:\test\other\child" },
        };

        var result = RootPathPolicy.CollapseNested(roots);

        result.Roots.Select(root => root.Path).Should().Equal(@"C:\test\other", @"C:\test\root");
        result.DroppedPaths.Should().Equal(@"C:\test\root\src\deep", @"C:\test\other\child");
    }

    [Fact]
    public void CollapseNested_is_segment_aware_and_case_insensitive()
    {
        var roots = new List<RootConfiguration>
        {
            new() { Path = @"C:\TEST\ROOT" },
            new() { Path = @"C:\test\root2" },
            new() { Path = @"c:/test/root/bin" },
        };

        var result = RootPathPolicy.CollapseNested(roots);

        result.Roots.Select(root => root.Path).Should().Equal(@"C:\TEST\ROOT", @"C:\test\root2");
        result.DroppedPaths.Should().Equal(@"c:\test\root\bin");
    }

    [Fact]
    public void CollapseNested_keeps_duplicates_and_relative_paths_untouched()
    {
        var roots = new List<RootConfiguration>
        {
            new() { Path = @"C:\test\root" },
            new() { Path = @"C:\test\root" },
            new() { Path = @"relative\root" },
            new() { Path = "  " },
        };

        var result = RootPathPolicy.CollapseNested(roots);

        result.Roots.Should().HaveCount(4);
        result.DroppedPaths.Should().BeEmpty();
    }

    [Fact]
    public void FindContainingPath_returns_strictly_containing_root_or_null()
    {
        var roots = new[] { @"C:\test\root", @"C:\test\other" };

        RootPathPolicy.FindContainingPath(roots, @"C:\test\root\src").Should().Be(@"C:\test\root");
        RootPathPolicy.FindContainingPath(roots, @"C:\TEST\OTHER\nested\deep").Should().Be(@"C:\test\other");
        RootPathPolicy.FindContainingPath(roots, @"C:\test\root").Should().BeNull();
        RootPathPolicy.FindContainingPath(roots, @"C:\test\root2").Should().BeNull();
        RootPathPolicy.FindContainingPath(roots, "").Should().BeNull();
    }
}
