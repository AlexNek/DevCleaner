namespace DevCleaner.Domain;

/// <summary>Event args raised when an update check completes.</summary>
public sealed class UpdateCheckCompletedEventArgs : EventArgs
{
    public UpdateCheckCompletedEventArgs(UpdateCheckResult result, bool reportErrors, bool isError = false)
    {
        Result = result;
        ReportErrors = reportErrors;
        IsError = isError;
    }

    public UpdateCheckResult Result { get; }

    /// <summary>True when the check was triggered by an explicit user action.</summary>
    public bool ReportErrors { get; }

    /// <summary>True when the check failed (no feed configured, network error, parse failure).</summary>
    public bool IsError { get; }
}
