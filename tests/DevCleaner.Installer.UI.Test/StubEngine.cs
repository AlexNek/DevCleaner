using System.Security;
using WixToolset.BootstrapperApplicationApi;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// Stand-in for Burn's <see cref="IEngine"/>: records the calls the gateway forwards and
/// answers the variable reads from dictionaries. Nothing outside these members is reachable
/// from the installer, so every other member fails loudly instead of pretending.
/// </summary>
public sealed class StubEngine : IEngine
{
    private readonly Dictionary<string, string> _strings = new();
    private readonly Dictionary<string, long> _numerics = new();

    /// <summary>What <c>FormatString</c> answers, keyed by the reference written without brackets.</summary>
    public Dictionary<string, string> Expanded { get; } = new();

    /// <summary>Set when a read should throw the way Burn does for a variable that is not declared.</summary>
    public bool ThrowOnRead { get; set; }

    public int DetectCalls { get; private set; }
    public List<LaunchAction> Planned { get; } = new();
    public List<IntPtr> AppliedTo { get; } = new();
    public List<int> QuitWith { get; } = new();
    public Dictionary<string, string> SetStrings { get; } = new();
    public Dictionary<string, long> SetNumerics { get; } = new();

    /// <summary>The <c>formatted</c> flag as Burn received it; the gateway must always pass false.</summary>
    public List<bool> SetFormatted { get; } = new();

    /// <summary>Every reference <c>FormatString</c> was asked to expand, verbatim.</summary>
    public List<string> FormatRequests { get; } = new();

    public int PackageCount => 0;

    public void Detect() => DetectCalls++;

    public void Detect(IntPtr hwndParent) => DetectCalls++;

    public void Plan(LaunchAction action) => Planned.Add(action);

    public void Apply(IntPtr hwndParent) => AppliedTo.Add(hwndParent);

    public void Quit(int exitCode) => QuitWith.Add(exitCode);

    public void SetVariableString(string name, string value, bool formatted)
    {
        SetStrings[name] = value;
        SetFormatted.Add(formatted);
    }

    public void SetVariableString(string name, SecureString value, bool formatted) =>
        throw new NotSupportedException("The installer never writes a secure string.");

    public void SetVariableNumeric(string name, long value) => SetNumerics[name] = value;

    public string GetVariableString(string name)
    {
        if (ThrowOnRead)
            throw new InvalidOperationException($"Variable not found: {name}");

        return _strings.TryGetValue(name, out var value) ? value : string.Empty;
    }

    public long GetVariableNumeric(string name)
    {
        if (ThrowOnRead)
            throw new InvalidOperationException($"Variable not found: {name}");

        // Burn fails a read of a variable it never declared, so an absent key answers the same way:
        // a declared 0 has to stay distinguishable from a missing one.
        if (!_numerics.TryGetValue(name, out var value))
            throw new InvalidOperationException($"Variable not found: {name}");
        return value;
    }

    public SecureString GetVariableSecureString(string name) =>
        throw new NotSupportedException("The installer never reads a secure variable.");

    public string FormatString(string format)
    {
        if (ThrowOnRead)
            throw new InvalidOperationException($"Variable not found: {format}");

        // Burn expands "[Name]" references; the key is the bare name inside the brackets.
        FormatRequests.Add(format);
        var key = format.TrimStart('[').TrimEnd(']');
        return Expanded.TryGetValue(key, out var value) ? value : string.Empty;
    }

    public void SetVariableVersion(string name, string value) => _strings[name] = value;

    public string GetVariableVersion(string name) => GetVariableString(name);

    public string GetRelatedBundleVariable(string bundleId, string name) => GetVariableString(name);

    public bool ContainsVariable(string name) => _strings.ContainsKey(name) || _numerics.ContainsKey(name);

    public string EscapeString(string input) => input;

    public bool EvaluateCondition(string condition) => true;

    public int CompareVersions(string version1, string version2) => string.CompareOrdinal(version1, version2);

    public bool Elevate(IntPtr hwndParent) => true;

    public void CloseSplashScreen() => throw new NotSupportedException("The installer shows no splash screen.");

    public void Log(LogLevel level, string message) => throw new NotSupportedException("No Burn logging in a test.");

    public void LaunchApprovedExe(IntPtr hwndParent, string approvedExeForElevationId, string arguments) =>
        throw new NotSupportedException("The installer uses no approved exe.");

    public void LaunchApprovedExe(IntPtr hwndParent, string approvedExeForElevationId, string arguments, int waitForInputIdleTimeout) =>
        throw new NotSupportedException("The installer uses no approved exe.");

    public void SetUpdate(string localSource, string downloadSource, long size, UpdateHashType hashType, string hash, string updatePackageId) =>
        throw new NotSupportedException("The installer offers no update package.");

    public void SetUpdateSource(string url) => throw new NotSupportedException("The installer downloads no update.");

    public void SetLocalSource(string packageOrContainerId, string payloadId, string path) =>
        throw new NotSupportedException("The installer redirects no payload.");

    public void SetDownloadSource(string packageOrContainerId, string payloadId, string url, string user, string password) =>
        throw new NotSupportedException("The installer redirects no download.");

    public int SendEmbeddedError(int errorCode, string message, int uiHint) => 0;

    public int SendEmbeddedProgress(int progressPercentage, int overallPercentage) => 0;

    /// <summary>Seeds the value <see cref="GetVariableString"/> and <see cref="GetVariableNumeric"/> answer.</summary>
    public StubEngine With(string name, string value)
    {
        _strings[name] = value;
        return this;
    }

    /// <summary>Seeds the value <see cref="GetVariableNumeric"/> answers. An unseeded name throws, as Burn's read does.</summary>
    public StubEngine With(string name, long value)
    {
        _numerics[name] = value;
        return this;
    }
}
