using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DevCleaner.Application;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Shared progress and status display for scan and cleanup runs: phase text, determinate or
/// indeterminate progress values, live elapsed time and the status line.
/// </summary>
public sealed partial class OperationProgressViewModel : ObservableObject
{
    private readonly TimeProvider _timeProvider;
    private readonly DispatcherTimer _elapsedTimer;
    private int _lastKnownCandidates;
    private long? _operationStartedTimestamp;
    private long? _pausedAtTimestamp;
    private TimeSpan _pausedDuration;
    private bool _isCleanupPaused;
    private bool _isCleanupPauseOrStopRequested;

    public OperationProgressViewModel(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _elapsedTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _elapsedTimer.Tick += (_, _) => RefreshElapsed();
    }

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasElapsed))]
    private string _elapsedText = string.Empty;

    [ObservableProperty]
    private bool _isIndeterminate;

    [ObservableProperty]
    private bool _isDeterminate;

    [ObservableProperty]
    private double _value;

    [ObservableProperty]
    private double _maximum = 1;

    /// <summary>True while a live elapsed-time label is shown for a running operation.</summary>
    public bool HasElapsed => ElapsedText.Length > 0;

    /// <summary>Prepares the progress display for a discovery scan and starts the live elapsed timer.</summary>
    public void BeginScan()
    {
        _lastKnownCandidates = 0;
        IsIndeterminate = true;
        IsDeterminate = false;
        Value = 0;
        Maximum = 1;
        StatusText = "Scanning…";
        StartElapsed();
    }

    /// <summary>Stops the live elapsed timer and clears the elapsed-time label when a scan ends.</summary>
    public void EndScan()
    {
        StopElapsed();
        IsIndeterminate = false;
        IsDeterminate = false;
    }

    /// <summary>Hides determinate progress and clears the elapsed-time label when a cleanup run ends.</summary>
    public void EndCleanup()
    {
        StopElapsed();
        _isCleanupPaused = false;
        _isCleanupPauseOrStopRequested = false;
        IsIndeterminate = false;
        IsDeterminate = false;
    }

    /// <summary>Updates the live elapsed-time label from the operation start timestamp, excluding paused time.</summary>
    public void RefreshElapsed()
    {
        if (_operationStartedTimestamp is null)
        {
            return;
        }

        var elapsed = _timeProvider.GetElapsedTime(_operationStartedTimestamp.Value) - _pausedDuration;
        if (_pausedAtTimestamp is not null)
        {
            elapsed -= _timeProvider.GetElapsedTime(_pausedAtTimestamp.Value);
        }

        ElapsedText = $"Elapsed {DisplayFormat.Duration(elapsed)}";
    }

    /// <summary>Prepares the progress display for a cleanup run with the expected item count and starts the live elapsed timer.</summary>
    public void BeginCleanup(int totalItems)
    {
        IsIndeterminate = false;
        IsDeterminate = true;
        Value = 0;
        Maximum = Math.Max(1, totalItems);
        StatusText = "Cleanup in progress…";
        _isCleanupPaused = false;
        _isCleanupPauseOrStopRequested = false;
        StartElapsed();
    }

    /// <summary>Shows that a pause was requested and will take effect after the current item finishes.</summary>
    public void MarkCleanupPausing()
    {
        _isCleanupPauseOrStopRequested = true;
        StatusText = "Pausing after the current item…";
    }

    /// <summary>Shows that the cleanup will stop after the current item and leave the remaining items for a later run.</summary>
    public void MarkCleanupStopping()
    {
        _isCleanupPauseOrStopRequested = true;
        StatusText = "Stopping after the current item; remaining items stay marked for a later run…";
    }

    /// <summary>Shows the cleanup as paused between items and freezes the elapsed label.</summary>
    public void MarkCleanupPaused()
    {
        _isCleanupPaused = true;
        _isCleanupPauseOrStopRequested = false;
        _pausedAtTimestamp ??= _timeProvider.GetTimestamp();
        StatusText = PausedStatusText();
    }

    /// <summary>Shows the cleanup as running again and resumes the elapsed label.</summary>
    public void MarkCleanupResumed()
    {
        if (_pausedAtTimestamp is not null)
        {
            _pausedDuration += _timeProvider.GetElapsedTime(_pausedAtTimestamp.Value);
            _pausedAtTimestamp = null;
        }

        _isCleanupPaused = false;
        _isCleanupPauseOrStopRequested = false;
        StatusText = "Cleanup resumed.";
    }

    /// <summary>Updates progress and status from a scan progress report.</summary>
    public void ApplyScanProgress(ScanProgress progress)
    {
        if (string.Equals(progress.Phase, "Analyzing", StringComparison.OrdinalIgnoreCase))
        {
            IsIndeterminate = false;
            IsDeterminate = true;
            Maximum = Math.Max(1, Math.Max(_lastKnownCandidates, progress.CandidatesFound));
            Value = Math.Min(progress.CandidatesFound, Maximum);
            StatusText = $"Analyzing {Value:0}/{Maximum:0}: {progress.CurrentPath}";
            return;
        }

        if (string.Equals(progress.Phase, "Discovering", StringComparison.OrdinalIgnoreCase))
        {
            _lastKnownCandidates = progress.CandidatesFound;
            IsIndeterminate = true;
            IsDeterminate = false;
            StatusText = $"Discovering: {progress.DirectoriesVisited} directories visited, {progress.CandidatesFound} candidates found.";
            return;
        }

        if (string.Equals(progress.Phase, "Checking roots", StringComparison.OrdinalIgnoreCase))
        {
            IsIndeterminate = true;
            IsDeterminate = false;
            StatusText = $"Checking roots: {progress.DirectoriesVisited} folders inspected.";
        }
    }

    /// <summary>Updates progress and status from a per-item cleanup report.</summary>
    public void ApplyCleanupProgress(CleanupProgress item)
    {
        Maximum = Math.Max(Maximum, item.Total);
        Value = Math.Min(item.Processed, Maximum);
        StatusText = _isCleanupPaused
            ? PausedStatusText()
            : $"{DisplayFormat.OutcomeLabel(item.Outcome)} ({item.Processed}/{item.Total}): {item.Path}"
                + (string.IsNullOrWhiteSpace(item.Reason) ? string.Empty : $" — {item.Reason}");
    }

    /// <summary>Updates the status line from a started cleanup item or its running recycle counts.</summary>
    public void ApplyCleanupActivity(CleanupActivity item)
    {
        if (_isCleanupPaused || _isCleanupPauseOrStopRequested)
        {
            return;
        }

        Maximum = Math.Max(Maximum, item.Total);
        StatusText = item.Stage switch
        {
            CleanupItemStage.Recycling when item.WorkTotal > 0 =>
                $"Recycling ({item.Current}/{item.Total}): {item.Path} — {item.WorkDone}/{item.WorkTotal} work points",
            CleanupItemStage.Recycling => $"Recycling ({item.Current}/{item.Total}): {item.Path}…",
            _ => $"Verifying ({item.Current}/{item.Total}): {item.Path}…",
        };
    }

    private void StartElapsed()
    {
        _pausedAtTimestamp = null;
        _pausedDuration = TimeSpan.Zero;
        _operationStartedTimestamp = _timeProvider.GetTimestamp();
        ElapsedText = "Elapsed 0.0 s";
        _elapsedTimer.Start();
    }

    private void StopElapsed()
    {
        _elapsedTimer.Stop();
        _operationStartedTimestamp = null;
        _pausedAtTimestamp = null;
        _pausedDuration = TimeSpan.Zero;
        ElapsedText = string.Empty;
    }

    private string PausedStatusText()
    {
        return $"Paused at {Value:0}/{Maximum:0}. Resume to continue.";
    }
}
