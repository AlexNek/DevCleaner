namespace DevCleaner.Infrastructure;

/// <summary>First JSON-lines record of a run file holding the run metadata.</summary>
internal sealed record HistoryRunHeader
{
    public required string Kind { get; init; }

    public required string Id { get; init; }

    public DateTime StartedUtc { get; init; }

    public DateTime CompletedUtc { get; init; }

    public string? ProfileName { get; init; }
}
