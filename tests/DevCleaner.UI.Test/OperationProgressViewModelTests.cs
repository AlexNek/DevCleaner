using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class OperationProgressViewModelTests
{
    [Fact]
    public void BeginScan_resets_to_indeterminate_state()
    {
        var vm = new OperationProgressViewModel();
        vm.ApplyScanProgress(new ScanProgress("Discovering", 5, 2, @"C:\test\root", @"C:\test\root\a"));
        vm.ApplyCleanupProgress(new CleanupProgress(1, 3, @"C:\test\root\a\bin", ActionOutcome.Recycled, null));

        vm.BeginScan();

        vm.IsIndeterminate.Should().BeTrue();
        vm.IsDeterminate.Should().BeFalse();
        vm.Value.Should().Be(0);
        vm.Maximum.Should().Be(1);
        vm.StatusText.Should().Be("Scanning…");
        vm.ElapsedText.Should().Be("Elapsed 0.0 s");
        vm.HasElapsed.Should().BeTrue();
    }

    [Fact]
    public void BeginScan_RefreshElapsed_and_EndScan_update_the_live_elapsed_label()
    {
        var time = new FakeTimeProvider();
        var vm = new OperationProgressViewModel(time);
        vm.RefreshElapsed();
        vm.ElapsedText.Should().BeEmpty();
        vm.HasElapsed.Should().BeFalse();

        vm.BeginScan();
        time.Advance(TimeSpan.FromMilliseconds(12500));
        vm.RefreshElapsed();

        vm.ElapsedText.Should().Be("Elapsed 12.5 s");
        vm.HasElapsed.Should().BeTrue();

        time.Advance(TimeSpan.FromSeconds(70));
        vm.RefreshElapsed();
        vm.ElapsedText.Should().Be("Elapsed 1 min 22 s");

        vm.EndScan();
        vm.ElapsedText.Should().BeEmpty();
        vm.HasElapsed.Should().BeFalse();
        vm.IsIndeterminate.Should().BeFalse();
        vm.IsDeterminate.Should().BeFalse();
        time.Advance(TimeSpan.FromSeconds(5));
        vm.RefreshElapsed();
        vm.ElapsedText.Should().BeEmpty();
    }

    [Fact]
    public void EndCleanup_hides_determinate_progress()
    {
        var vm = new OperationProgressViewModel();
        vm.BeginCleanup(2);
        vm.IsDeterminate.Should().BeTrue();

        vm.EndCleanup();

        vm.IsIndeterminate.Should().BeFalse();
        vm.IsDeterminate.Should().BeFalse();
    }

    [Fact]
    public void BeginCleanup_uses_determinate_maximum_with_a_minimum_of_one()
    {
        var vm = new OperationProgressViewModel();

        vm.BeginCleanup(0);
        vm.IsIndeterminate.Should().BeFalse();
        vm.IsDeterminate.Should().BeTrue();
        vm.Value.Should().Be(0);
        vm.Maximum.Should().Be(1);
        vm.StatusText.Should().Be("Cleanup in progress…");

        vm.BeginCleanup(5);
        vm.Maximum.Should().Be(5);
    }

    [Fact]
    public void ApplyScanProgress_discovering_reports_indeterminate_status_and_remembers_candidates()
    {
        var vm = new OperationProgressViewModel();

        vm.ApplyScanProgress(new ScanProgress("Discovering", 12, 3, @"C:\test\root", @"C:\test\root\a"));

        vm.IsIndeterminate.Should().BeTrue();
        vm.IsDeterminate.Should().BeFalse();
        vm.Maximum.Should().Be(1);
        vm.StatusText.Should().Be("Discovering: 12 directories visited, 3 candidates found.");
    }

    [Fact]
    public void ApplyScanProgress_checking_roots_reports_indeterminate_status()
    {
        var vm = new OperationProgressViewModel();

        vm.ApplyScanProgress(new ScanProgress("Checking roots", 7, 0, @"C:\test\root", @"C:\test\root\sub"));

        vm.IsIndeterminate.Should().BeTrue();
        vm.IsDeterminate.Should().BeFalse();
        vm.StatusText.Should().Be("Checking roots: 7 folders inspected.");
    }

    [Fact]
    public void ApplyScanProgress_analyzing_uses_the_larger_of_last_candidates_and_reported_candidates()
    {
        var vm = new OperationProgressViewModel();
        vm.ApplyScanProgress(new ScanProgress("Discovering", 12, 3, @"C:\test\root", @"C:\test\root\a"));

        vm.ApplyScanProgress(new ScanProgress("Analyzing", 12, 1, @"C:\test\root", @"C:\test\root\a\bin"));

        vm.IsIndeterminate.Should().BeFalse();
        vm.IsDeterminate.Should().BeTrue();
        vm.Maximum.Should().Be(3);
        vm.Value.Should().Be(1);
        vm.StatusText.Should().Be(@"Analyzing 1/3: C:\test\root\a\bin");

        vm.ApplyScanProgress(new ScanProgress("Analyzing", 12, 5, @"C:\test\root", @"C:\test\root\b\obj"));

        vm.Maximum.Should().Be(5);
        vm.Value.Should().Be(5);
        vm.StatusText.Should().Be(@"Analyzing 5/5: C:\test\root\b\obj");
    }

    [Fact]
    public void ApplyScanProgress_analyzing_without_candidates_keeps_minimum_maximum_and_ignores_unknown_phase()
    {
        var vm = new OperationProgressViewModel();

        vm.ApplyScanProgress(new ScanProgress("Analyzing", 1, 0, null, @"C:\test\root\a\bin"));

        vm.IsIndeterminate.Should().BeFalse();
        vm.IsDeterminate.Should().BeTrue();
        vm.Maximum.Should().Be(1);
        vm.Value.Should().Be(0);
        vm.StatusText.Should().Be(@"Analyzing 0/1: C:\test\root\a\bin");

        vm.ApplyScanProgress(new ScanProgress("Unknown", 9, 9, null, @"C:\test\root\other"));

        vm.StatusText.Should().Be(@"Analyzing 0/1: C:\test\root\a\bin");
        vm.Maximum.Should().Be(1);
    }

    [Fact]
    public void ApplyCleanupProgress_formats_outcome_counts_path_and_reason()
    {
        var vm = new OperationProgressViewModel();
        vm.BeginCleanup(3);

        vm.ApplyCleanupProgress(new CleanupProgress(1, 3, @"C:\test\root\a\bin", ActionOutcome.Recycled, null));
        vm.Maximum.Should().Be(3);
        vm.Value.Should().Be(1);
        vm.StatusText.Should().Be(@"Recycled (1/3): C:\test\root\a\bin");

        vm.ApplyCleanupProgress(new CleanupProgress(2, 3, @"C:\test\root\b\obj", ActionOutcome.Moved, "destination exists; skipped."));
        vm.Value.Should().Be(2);
        vm.StatusText.Should().Be(@"Moved (2/3): C:\test\root\b\obj — destination exists; skipped.");

        vm.ApplyCleanupProgress(new CleanupProgress(3, 3, @"C:\test\root\c\out", ActionOutcome.Skipped, "  "));
        vm.Value.Should().Be(3);
        vm.StatusText.Should().Be(@"Skipped (3/3): C:\test\root\c\out");
    }

    [Fact]
    public void ApplyCleanupProgress_grows_maximum_when_total_exceeds_current_maximum()
    {
        var vm = new OperationProgressViewModel();

        vm.ApplyCleanupProgress(new CleanupProgress(1, 4, @"C:\test\root\a\bin", ActionOutcome.Removed, null));

        vm.Maximum.Should().Be(4);
        vm.Value.Should().Be(1);
        vm.StatusText.Should().Be(@"Removed (1/4): C:\test\root\a\bin");
    }

    [Fact]
    public void BeginCleanup_starts_the_live_elapsed_label_and_EndCleanup_clears_it()
    {
        var time = new FakeTimeProvider();
        var vm = new OperationProgressViewModel(time);

        vm.BeginCleanup(3);
        vm.ElapsedText.Should().Be("Elapsed 0.0 s");
        vm.HasElapsed.Should().BeTrue();

        time.Advance(TimeSpan.FromMilliseconds(12500));
        vm.RefreshElapsed();
        vm.ElapsedText.Should().Be("Elapsed 12.5 s");

        vm.EndCleanup();
        vm.ElapsedText.Should().BeEmpty();
        vm.HasElapsed.Should().BeFalse();
        time.Advance(TimeSpan.FromSeconds(5));
        vm.RefreshElapsed();
        vm.ElapsedText.Should().BeEmpty();
    }

    [Fact]
    public void Pause_marks_status_freezes_elapsed_and_resume_continues_the_timer()
    {
        var time = new FakeTimeProvider();
        var vm = new OperationProgressViewModel(time);
        vm.BeginCleanup(10);
        vm.ApplyCleanupProgress(new CleanupProgress(2, 10, @"C:\test\root\a\bin", ActionOutcome.Recycled, null));
        time.Advance(TimeSpan.FromSeconds(2));

        vm.MarkCleanupPaused();

        vm.StatusText.Should().Be("Paused at 2/10. Resume to continue.");
        time.Advance(TimeSpan.FromSeconds(5));
        vm.RefreshElapsed();
        vm.ElapsedText.Should().Be("Elapsed 2.0 s");

        vm.ApplyCleanupProgress(new CleanupProgress(3, 10, @"C:\test\root\b\obj", ActionOutcome.Recycled, null));
        vm.Value.Should().Be(3);
        vm.StatusText.Should().Be("Paused at 3/10. Resume to continue.");

        vm.MarkCleanupResumed();
        vm.StatusText.Should().Be("Cleanup resumed.");
        vm.ApplyCleanupProgress(new CleanupProgress(4, 10, @"C:\test\root\c\out", ActionOutcome.Recycled, null));
        vm.StatusText.Should().Be(@"Recycled (4/10): C:\test\root\c\out");

        time.Advance(TimeSpan.FromSeconds(1));
        vm.RefreshElapsed();
        vm.ElapsedText.Should().Be("Elapsed 3.0 s");

        vm.EndCleanup();
        vm.ElapsedText.Should().BeEmpty();
        vm.HasElapsed.Should().BeFalse();
    }

    [Fact]
    public void Pause_request_reports_pausing_until_the_gate_holds()
    {
        var time = new FakeTimeProvider();
        var vm = new OperationProgressViewModel(time);
        vm.BeginCleanup(10);
        vm.ApplyCleanupProgress(new CleanupProgress(1, 10, @"C:\test\root\a\bin", ActionOutcome.Recycled, null));
        time.Advance(TimeSpan.FromSeconds(1));

        vm.MarkCleanupPausing();

        vm.StatusText.Should().Be("Pausing after the current item…");
        time.Advance(TimeSpan.FromSeconds(2));
        vm.RefreshElapsed();
        vm.ElapsedText.Should().Be("Elapsed 3.0 s");

        vm.MarkCleanupPaused();

        vm.StatusText.Should().Be("Paused at 1/10. Resume to continue.");
        time.Advance(TimeSpan.FromSeconds(5));
        vm.RefreshElapsed();
        vm.ElapsedText.Should().Be("Elapsed 3.0 s");
    }

    [Fact]
    public void MarkCleanupStopping_reports_stopping_after_the_current_item()
    {
        var vm = new OperationProgressViewModel();
        vm.BeginCleanup(3);

        vm.MarkCleanupStopping();

        vm.StatusText.Should().Be("Stopping after the current item; remaining items stay marked for a later run…");
    }

    [Fact]
    public void ApplyCleanupActivity_shows_the_started_item_and_running_recycle_counts()
    {
        var vm = new OperationProgressViewModel();
        vm.BeginCleanup(3);

        vm.ApplyCleanupActivity(new CleanupActivity(1, 3, @"C:\test\root\a\bin", CleanupItemStage.Started));
        vm.StatusText.Should().Be(@"Verifying (1/3): C:\test\root\a\bin…");

        vm.ApplyCleanupActivity(new CleanupActivity(1, 3, @"C:\test\root\a\bin", CleanupItemStage.Recycling, 2, 10));
        vm.StatusText.Should().Be(@"Recycling (1/3): C:\test\root\a\bin — 2/10 work points");

        vm.ApplyCleanupActivity(new CleanupActivity(1, 3, @"C:\test\root\a\bin", CleanupItemStage.Recycling));
        vm.StatusText.Should().Be(@"Recycling (1/3): C:\test\root\a\bin…");

        vm.ApplyCleanupActivity(new CleanupActivity(1, 5, @"C:\test\root\a\bin", CleanupItemStage.Started));
        vm.Maximum.Should().Be(5);
    }

    [Fact]
    public void ApplyCleanupActivity_is_ignored_while_paused()
    {
        var vm = new OperationProgressViewModel();
        vm.BeginCleanup(3);
        vm.ApplyCleanupProgress(new CleanupProgress(1, 3, @"C:\test\root\a\bin", ActionOutcome.Recycled, null));
        vm.MarkCleanupPaused();

        vm.ApplyCleanupActivity(new CleanupActivity(2, 3, @"C:\test\root\b\obj", CleanupItemStage.Started));

        vm.StatusText.Should().Be("Paused at 1/3. Resume to continue.");
        vm.Maximum.Should().Be(3);
    }

    [Fact]
    public void ApplyCleanupActivity_is_ignored_after_pause_is_requested_until_the_gate_holds()
    {
        var vm = new OperationProgressViewModel();
        vm.BeginCleanup(3);
        vm.ApplyCleanupActivity(new CleanupActivity(1, 3, @"C:\test\root\a\bin", CleanupItemStage.Recycling, 1, 4));

        vm.MarkCleanupPausing();
        vm.ApplyCleanupActivity(new CleanupActivity(1, 3, @"C:\test\root\a\bin", CleanupItemStage.Recycling, 2, 4));
        vm.StatusText.Should().Be("Pausing after the current item…");

        vm.MarkCleanupPaused();
        vm.StatusText.Should().Be("Paused at 0/3. Resume to continue.");

        vm.MarkCleanupResumed();
        vm.ApplyCleanupActivity(new CleanupActivity(2, 3, @"C:\test\root\b\obj", CleanupItemStage.Started));
        vm.StatusText.Should().Be(@"Verifying (2/3): C:\test\root\b\obj…");
    }

    [Fact]
    public void ApplyCleanupActivity_is_ignored_after_stop_is_requested()
    {
        var vm = new OperationProgressViewModel();
        vm.BeginCleanup(3);
        vm.ApplyCleanupActivity(new CleanupActivity(1, 3, @"C:\test\root\a\bin", CleanupItemStage.Recycling, 1, 4));

        vm.MarkCleanupStopping();
        vm.ApplyCleanupActivity(new CleanupActivity(1, 3, @"C:\test\root\a\bin", CleanupItemStage.Recycling, 2, 4));

        vm.StatusText.Should().Be("Stopping after the current item; remaining items stay marked for a later run…");
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _timestamp;

        public void Advance(TimeSpan by) => _timestamp += by.Ticks;
    }
}
