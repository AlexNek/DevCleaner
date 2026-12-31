using DevCleaner.Installer.Services;
using FluentAssertions;
using WixToolset.BootstrapperApplicationApi;
using Xunit;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The gateway over a stub engine and a fake event source: what it forwards, the single
/// <c>ReadVariable</c> definition (<c>D4</c>, <c>P5</c>) and the whole
/// <see cref="InstallerAction"/> → Burn <c>LaunchAction</c> map (<c>W35</c>).
/// </summary>
public sealed class BurnEngineGatewayTests
{
    [Theory]
    [InlineData(InstallerAction.Install, LaunchAction.Install)]
    [InlineData(InstallerAction.Repair, LaunchAction.Repair)]
    [InlineData(InstallerAction.Uninstall, LaunchAction.Uninstall)]
    [InlineData(InstallerAction.UpdateReplace, LaunchAction.UpdateReplace)]
    [InlineData(InstallerAction.Modify, LaunchAction.Modify)]
    [InlineData(InstallerAction.Layout, LaunchAction.Layout)]
    [InlineData(InstallerAction.Cache, LaunchAction.Cache)]
    [InlineData(InstallerAction.UnsafeUninstall, LaunchAction.UnsafeUninstall)]
    [InlineData(InstallerAction.UpdateReplaceEmbedded, LaunchAction.UpdateReplaceEmbedded)]
    public void Plan_forwards_every_installer_action_as_its_burn_value(InstallerAction action, LaunchAction expected)
    {
        var engine = new StubEngine();
        var gateway = new BurnEngineGateway(engine, new FakeBurnEventSource());

        gateway.Plan(action);

        engine.Planned.Should().Equal(expected);
    }

    [Fact]
    public void ReadVariable_expands_the_reference_so_brackets_stay_literal()
    {
        var engine = new StubEngine();
        engine.Expanded["InstallFolder"] = @"D:\Apps\DevCleaner [Tools]";
        var gateway = new BurnEngineGateway(engine, new FakeBurnEventSource());

        gateway.ReadVariable("InstallFolder").Should().Be(@"D:\Apps\DevCleaner [Tools]");
        engine.FormatRequests.Should().Equal("[InstallFolder]");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ReadVariable_answers_null_for_an_empty_value(string value)
    {
        var engine = new StubEngine();
        engine.Expanded["InstallFolder"] = value;
        var gateway = new BurnEngineGateway(engine, new FakeBurnEventSource());

        gateway.ReadVariable("InstallFolder").Should().BeNull();
    }

    [Fact]
    public void ReadVariable_answers_null_when_burn_does_not_know_the_variable()
    {
        var engine = new StubEngine { ThrowOnRead = true };
        var gateway = new BurnEngineGateway(engine, new FakeBurnEventSource());

        gateway.ReadVariable("InstallFolder").Should().BeNull();
        gateway.GetVariableString("WixBundleVersion").Should().BeNull();
        gateway.GetVariableNumeric("WixBundleInstalled").Should().BeNull();
    }

    [Fact]
    public void Reads_pass_the_declared_values_through()
    {
        var engine = new StubEngine().With("WixBundleVersion", "1.2.3")
            .With("WixBundleInstalled", 1L)
            .With("DeclaredZero", 0L);
        var gateway = new BurnEngineGateway(engine, new FakeBurnEventSource());

        gateway.GetVariableString("WixBundleVersion").Should().Be("1.2.3");
        gateway.GetVariableNumeric("WixBundleInstalled").Should().Be(1);
        // A declared zero is a value and survives the read; an undeclared name is Burn's failure,
        // which the gateway turns into null rather than into 0.
        gateway.GetVariableNumeric("DeclaredZero").Should().Be(0);
        gateway.GetVariableNumeric("NotDeclared").Should().BeNull();
    }

    [Fact]
    public void Writes_never_format_a_string_value()
    {
        var engine = new StubEngine();
        var gateway = new BurnEngineGateway(engine, new FakeBurnEventSource());

        gateway.SetVariableString("InstallFolder", @"D:\Apps\DevCleaner [Tools]");
        gateway.SetVariableNumeric("InstallDesktopShortcut", 1);

        engine.SetStrings["InstallFolder"].Should().Be(@"D:\Apps\DevCleaner [Tools]");
        engine.SetFormatted.Should().Equal(false);
        engine.SetNumerics["InstallDesktopShortcut"].Should().Be(1);
    }

    [Fact]
    public void Detect_Apply_and_Quit_reach_the_engine()
    {
        var engine = new StubEngine();
        var gateway = new BurnEngineGateway(engine, new FakeBurnEventSource());

        gateway.Detect();
        gateway.Apply((IntPtr)0x42);
        gateway.Quit(0);

        engine.DetectCalls.Should().Be(1);
        engine.AppliedTo.Should().Equal((IntPtr)0x42);
        engine.QuitWith.Should().Equal(0);
    }

    [Fact]
    public void Each_inbound_callback_is_forwarded_as_its_plain_record()
    {
        var events = new FakeBurnEventSource();
        var gateway = new BurnEngineGateway(new StubEngine(), events);
        var seen = new List<string>();

        gateway.DetectComplete += r => seen.Add($"detect:{r.Status}:{r.Succeeded}");
        gateway.DetectRelatedBundle += r => seen.Add($"bundle:{r.BundleId}:{r.Version}");
        gateway.DetectRelatedMsiPackage += r => seen.Add($"msi:{r.ProductCode}");
        gateway.PlanComplete += r => seen.Add($"plan:{r.Status}:{r.Succeeded}");
        gateway.ApplyBegin += _ => seen.Add("apply-begin");
        gateway.ApplyComplete += r => seen.Add($"applied:{r.Status}:{r.Succeeded}");
        gateway.ExecuteProgress += p => seen.Add($"progress:{p.OverallPercentage}");

        events.Raise(new DetectionResult(1));
        events.Raise(new RelatedBundleDetected("{bundle}", "1.0.0"));
        events.Raise(new RelatedMsiPackageDetected("{msi}"));
        events.Raise(new PlanCompleted(-1));
        events.Raise(new ApplyStarted());
        events.Raise(new ApplyCompleted(0));
        events.Raise(new ExecuteProgress(42));

        seen.Should().Equal(
            "detect:1:True",
            "bundle:{bundle}:1.0.0",
            "msi:{msi}",
            "plan:-1:False",
            "apply-begin",
            "applied:0:True",
            "progress:42");
    }
}
