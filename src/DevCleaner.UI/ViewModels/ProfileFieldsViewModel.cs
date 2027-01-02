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
                StatusMessage = ProfileRootList.DescribeDroppedNested(collapsed.DroppedPaths);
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
        if (ProfileRootList.DescribeInvalidAbsolute(path, normalized) is { } invalidMessage)
        {
            StatusMessage = invalidMessage;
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

        var nestedRoots = ProfileRootList.RemoveNested(Roots, normalized);
        Roots.Add(new RootItemViewModel(normalized, _templates, []));
        StatusMessage = nestedRoots.Count == 0
            ? $"Added root '{normalized}'. Built-in templates are detected automatically; user templates can be enabled if needed."
            : $"Added root '{normalized}' and removed nested root(s) {string.Join(", ", nestedRoots)}. Built-in templates are detected automatically; user templates can be enabled if needed.";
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

    /// <summary>
    /// Everything the user can edit here, flattened into one comparable string. A caller takes the stamp together
    /// with the record it snapshots for a write and asks for it again when that write lands: a different stamp
    /// means the user edited while the write was in flight, so what reached the store is older than the screen.
    /// </summary>
    public string ValueStamp()
    {
        var roots = string.Join("|", Roots.Select(root => $"{root.Path}={string.Join(",", root.EnabledTemplateIds)}"));
        var rules = string.Join(",", CustomRuleToggles.Where(toggle => toggle.IsEnabled).Select(toggle => toggle.RuleId));
        return string.Join(
            '\u001f',
            ProfileName,
            ExclusionsText,
            ArchiveDirectory,
            AgeThresholdDaysText,
            AllowPermanentDeletion ? "1" : "0",
            ProtectionLevel.ToString(),
            roots,
            rules);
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
            Exclusions = ListTextParser.SplitLines(ExclusionsText),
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

    private int ExclusionCount => ListTextParser.SplitLines(ExclusionsText).Count;
}
