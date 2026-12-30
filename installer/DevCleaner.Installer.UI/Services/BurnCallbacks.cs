namespace DevCleaner.Installer.Services;

// The plain payloads of the Burn seam: one record for each of the seven callbacks the
// installer forwards. They carry ints, strings and bools only, so no Burn event-args
// type leaves Services\ and the wizard state machine is testable without a Burn host.

/// <summary>Detection finished. <see cref="Status"/> is Burn's result (negative = failure).</summary>
public sealed record DetectionResult(int Status)
{
    public bool Succeeded => Status >= 0;
}

/// <summary>Planning finished. <see cref="Status"/> is Burn's result (negative = failure).</summary>
public sealed record PlanCompleted(int Status)
{
    public bool Succeeded => Status >= 0;
}

/// <summary>Burn started the apply pass.</summary>
public sealed record ApplyStarted;

/// <summary>Apply finished. <see cref="Status"/> is Burn's result (negative = failure).</summary>
public sealed record ApplyCompleted(int Status)
{
    public bool Succeeded => Status >= 0;
}

/// <summary>Overall execution progress, in percent.</summary>
public sealed record ExecuteProgress(int OverallPercentage);

/// <summary>A related bundle registration was detected (its identity and reported version).</summary>
public sealed record RelatedBundleDetected(string? BundleId, string? Version);

/// <summary>A related MSI product (same upgrade code) was detected.</summary>
public sealed record RelatedMsiPackageDetected(string? ProductCode);
