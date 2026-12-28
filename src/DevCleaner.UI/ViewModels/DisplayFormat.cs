using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Formats domain values for display in the UI.</summary>
public static class DisplayFormat
{
    /// <summary>Formats a byte count in binary units; null becomes an em dash.</summary>
    public static string Bytes(long? bytes)
    {
        if (bytes is null)
        {
            return "—";
        }

        double value = bytes.Value;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{value:0} B" : $"{value:0.0} {units[unit]}";
    }

    /// <summary>Formats the age of a UTC timestamp relative to now.</summary>
    public static string Age(DateTime? lastWriteUtc, DateTime nowUtc)
    {
        if (lastWriteUtc is null)
        {
            return "—";
        }

        var span = nowUtc - lastWriteUtc.Value;
        if (span < TimeSpan.Zero)
        {
            span = TimeSpan.Zero;
        }

        if (span.TotalDays < 1)
        {
            return "< 1 day";
        }

        if (span.TotalDays < 60)
        {
            return $"{(int)span.TotalDays} days";
        }

        if (span.TotalDays < 730)
        {
            return $"{span.TotalDays / 30.44:0.#} months";
        }

        return $"{span.TotalDays / 365.25:0.#} years";
    }

    /// <summary>Formats an age threshold in days as whole years, months or days, marked as a minimum ("3+ years").</summary>
    public static string AgeThreshold(int days)
    {
        if (days >= 365 && days % 365 == 0)
        {
            return days == 365 ? "1+ year" : $"{days / 365}+ years";
        }

        if (days >= 30 && days % 30 == 0)
        {
            return days == 30 ? "1+ month" : $"{days / 30}+ months";
        }

        return days == 1 ? "1+ day" : $"{days}+ days";
    }

    /// <summary>Formats an elapsed duration: seconds with one decimal below a minute, then minutes and hours.</summary>
    public static string Duration(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        if (elapsed.TotalSeconds < 60)
        {
            return $"{elapsed.TotalSeconds:0.0} s";
        }

        if (elapsed.TotalMinutes < 60)
        {
            return $"{(int)elapsed.TotalMinutes} min {elapsed.Seconds:00} s";
        }

        return $"{(int)elapsed.TotalHours} h {elapsed.Minutes:00} min";
    }

    /// <summary>Formats a UTC timestamp as local time, or an em dash when null.</summary>
    public static string LocalTime(DateTime? utc)
    {
        return utc is null ? "—" : utc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    }

    /// <summary>User-facing label for a cleanup decision.</summary>
    public static string DecisionLabel(CleanupDecision decision)
    {
        return decision switch
        {
            CleanupDecision.Keep => "Keep",
            CleanupDecision.Exclude => "Exclude",
            CleanupDecision.Archive => "Move to Archive",
            CleanupDecision.Recycle => "Recycle Bin",
            CleanupDecision.DeletePermanently => "Delete permanently",
            _ => decision.ToString(),
        };
    }

    /// <summary>User-facing label for a finding status.</summary>
    public static string StatusLabel(FindingStatus status)
    {
        return status switch
        {
            FindingStatus.Discovered => "Discovered",
            FindingStatus.Blocked => "Blocked",
            FindingStatus.Excluded => "Excluded",
            FindingStatus.Inaccessible => "Inaccessible",
            FindingStatus.Recycled => "Recycled",
            FindingStatus.Archived => "Archived",
            FindingStatus.Removed => "Removed",
            FindingStatus.Skipped => "Skipped",
            FindingStatus.Failed => "Failed",
            FindingStatus.Cancelled => "Cancelled",
            _ => status.ToString(),
        };
    }

    /// <summary>Formats the findings list summary strip.</summary>
    public static string FindingsSummary(int total, int listed, int selected, int actionable, long actionableBytes)
    {
        return $"{total:N0} findings ({listed:N0} listed) | {selected:N0} rows selected | "
            + $"{actionable:N0} marked for action, {Bytes(actionableBytes)} | "
            + "Nested findings are covered by their outer folder and never counted twice.";
    }

    /// <summary>User-facing label for an action outcome.</summary>
    public static string OutcomeLabel(ActionOutcome outcome)
    {
        return outcome switch
        {
            ActionOutcome.Recycled => "Recycled",
            ActionOutcome.Moved => "Moved",
            ActionOutcome.Removed => "Removed",
            ActionOutcome.Skipped => "Skipped",
            ActionOutcome.Failed => "Failed",
            ActionOutcome.Cancelled => "Cancelled",
            _ => outcome.ToString(),
        };
    }
}
