using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Editable fields of the selected profile: roots with per-root templates, custom rules,
/// exclusions, archive directory, age threshold, permanent-deletion opt-in and protection level.
/// </summary>
public sealed partial class ProfileFieldsViewModel : ObservableObject
{
    private IReadOnlyList<CleanupTemplate> _templates = [];
    private IReadOnlyList<CustomRule> _customRules = [];
    private bool _isLoading;

    public ProfileFieldsViewModel()
    {
        Roots.CollectionChanged += (_, _) => OnPropertyChanged(nameof(SummaryText));
        CustomRuleToggles.CollectionChanged += (_, _) => OnPropertyChanged(nameof(SummaryText));
    }

    /// <summary>Raised when the age-threshold text changes so staleness can be re-evaluated.</summary>
    public event Action? AgeThresholdChanged;

    public ObservableCollection<RootItemViewModel> Roots { get; } = [];

    public ObservableCollection<RuleToggleViewModel> CustomRuleToggles { get; } = [];

    /// <summary>One-line summary of the profile configuration for the sidebar.</summary>
    public string SummaryText
    {
        get
        {
            var roots = Roots.Count == 1 ? "1 root" : $"{Roots.Count} roots";
            var rules = CustomRuleToggles.Count == 1 ? "1 custom rule" : $"{CustomRuleToggles.Count} custom rules";
            var exclusions = ExclusionCount == 1 ? "1 exclusion" : $"{ExclusionCount} exclusions";
            return $"{roots} · {rules} · {exclusions}";
        }
    }

    [ObservableProperty]
    private string _profileName = string.Empty;

    [ObservableProperty]
    private string _exclusionsText = string.Empty;

    [ObservableProperty]
    private string _archiveDirectory = string.Empty;

    [ObservableProperty]
    private string _ageThresholdDaysText = string.Empty;

    [ObservableProperty]
    private bool _allowPermanentDeletion;

    [ObservableProperty]
    private ProtectionLevel _protectionLevel;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    partial void OnAgeThresholdDaysTextChanged(string value)
    {
        if (!_isLoading)
        {
            AgeThresholdChanged?.Invoke();
        }
    }

    partial void OnExclusionsTextChanged(string value)
    {
        OnPropertyChanged(nameof(SummaryText));
    }

    /// <summary>Loads templates and rules; rebuilds toggles preserving current checked state.</summary>
    public void LoadRules(
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> customRules,
        IEnumerable<string>? enabledRuleIds)
    {
        _templates = templates;
        _customRules = customRules;
        foreach (var root in Roots)
        {
            root.RebuildTemplates(_templates);
        }

        var enabled = enabledRuleIds ?? CustomRuleToggles.Where(toggle => toggle.IsEnabled).Select(toggle => toggle.RuleId);
        RebuildCustomRuleToggles(enabled);
    }

    /// <summary>Copies a profile's values into the editable fields.</summary>
    public void LoadProfile(Profile profile)
    {
        _isLoading = true;
        try
        {
            ProfileName = profile.Name;
            Roots.Clear();
            var collapsed = RootPathPolicy.CollapseNested(profile.Roots);
            foreach (var root in collapsed.Roots)
            {
                Roots.Add(new RootItemViewModel(root.Path, _templates, root.EnabledTemplateIds));
            }

            if (collapsed.DroppedPaths.Count > 0)
            {
                StatusMessage = DescribeDroppedNested(collapsed.DroppedPaths);
            }

            RebuildCustomRuleToggles(profile.CustomRuleIds);
            ExclusionsText = string.Join(Environment.NewLine, profile.Exclusions);
            ArchiveDirectory = profile.ArchiveDirectory ?? string.Empty;
            AgeThresholdDaysText = profile.AgeThresholdDays?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
            AllowPermanentDeletion = profile.AllowPermanentDeletion;
            ProtectionLevel = profile.ProtectionLevel;
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>Refreshes the exclusion text after a profile persisted elsewhere added an exclusion.</summary>
    public void UpdateExclusions(Profile profile)
    {
        _isLoading = true;
        try
        {
            ExclusionsText = string.Join(Environment.NewLine, profile.Exclusions);
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>Adds a root path to the current profile, avoiding duplicates and relative paths.</summary>
    public bool AddRootPath(string? path)
    {
        var normalized = PathText.Normalize(path);
        if (!TryValidateAbsolutePath(path, normalized))
        {
            return false;
        }

        if (Roots.Any(root => PathText.EqualsPath(root.Path, normalized)))
        {
            StatusMessage = $"Root '{normalized}' is already configured for this profile.";
            return false;
        }

        if (RootPathPolicy.FindContainingPath(Roots.Select(root => root.Path), normalized) is { } containingRoot)
        {
            StatusMessage = $"Root '{normalized}' is inside configured root '{containingRoot}' and was not added.";
            return false;
        }

        var nestedRoots = RemoveNestedRoots(normalized);
        Roots.Add(new RootItemViewModel(normalized, _templates, []));
        StatusMessage = nestedRoots.Count == 0
            ? $"Added root '{normalized}'. Built-in templates are detected automatically; user templates can be enabled if needed."
            : $"Added root '{normalized}' and removed nested root(s) {string.Join(", ", nestedRoots)}. Built-in templates are detected automatically; user templates can be enabled if needed.";
        return true;
    }

    private List<string> RemoveNestedRoots(string broaderPath)
    {
        var nested = Roots.Where(root => PathText.IsWithin(broaderPath, root.Path)).ToList();
        var removed = new List<string>(nested.Count);
        foreach (var root in nested)
        {
            Roots.Remove(root);
            removed.Add($"'{root.Path}'");
        }

        return removed;
    }

    private static string DescribeDroppedNested(IReadOnlyList<string> droppedPaths)
    {
        var list = string.Join(", ", droppedPaths.Select(path => $"'{path}'"));
        return droppedPaths.Count == 1
            ? $"Skipped nested root {list}: it is already inside another configured root."
            : $"Skipped nested roots {list}: they are already inside another configured root.";
    }

    private bool TryValidateAbsolutePath(string? path, string normalized)
    {
        if (normalized.Length == 0 || !PathText.IsAbsolute(normalized))
        {
            StatusMessage = $"'{path}' is not an absolute folder path.";
            return false;
        }

        return true;
    }

    /// <summary>Parses the age threshold in days; null means use the settings default.</summary>
    public int? ParseAgeThresholdDays()
    {
        if (string.IsNullOrWhiteSpace(AgeThresholdDaysText))
        {
            return null;
        }

        return int.TryParse(AgeThresholdDaysText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var days) && days >= 0
            ? days
            : null;
    }

    /// <summary>Builds a profile from the current field values.</summary>
    public Profile BuildProfile(string id)
    {
        var archive = string.IsNullOrWhiteSpace(ArchiveDirectory) ? null : PathText.Normalize(ArchiveDirectory);
        return new Profile
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(ProfileName) ? "Profile" : ProfileName.Trim(),
            Roots = Roots
                .Select(root => new RootConfiguration { Path = root.Path, EnabledTemplateIds = root.EnabledTemplateIds })
                .ToList(),
            CustomRuleIds = CustomRuleToggles.Where(toggle => toggle.IsEnabled).Select(toggle => toggle.RuleId).ToList(),
            Exclusions = SplitLines(ExclusionsText),
            ArchiveDirectory = string.IsNullOrWhiteSpace(archive) ? null : archive,
            AgeThresholdDays = ParseAgeThresholdDays(),
            AllowPermanentDeletion = AllowPermanentDeletion,
            ProtectionLevel = ProtectionLevel,
        };
    }

    private void RebuildCustomRuleToggles(IEnumerable<string> enabledIds)
    {
        var enabled = new HashSet<string>(enabledIds, StringComparer.OrdinalIgnoreCase);
        CustomRuleToggles.Clear();
        foreach (var rule in _customRules)
        {
            CustomRuleToggles.Add(new RuleToggleViewModel(rule.Id, rule.Name, enabled.Contains(rule.Id)));
        }
    }

    private int ExclusionCount => SplitLines(ExclusionsText).Count;

    private static IReadOnlyList<string> SplitLines(string text)
    {
        return text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 0)
            .ToList();
    }
}
