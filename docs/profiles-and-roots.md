# Profiles & Roots

A **profile** is a named set of scan roots together with the settings that apply to them. On first launch DevCleaner creates a **Default** profile; create as many more as you need — for example one per drive, one per kind of work, or one for a single large project tree. If you delete the last profile, a fresh **Default** profile is created.

## Managing profiles

The profile sidebar on the main window offers:

- **Profile** dropdown — switch the active profile
- **New profile** — create an empty profile
- **Delete profile** — remove the active profile; its saved scan session is removed too
- **Edit profile…** — opens the profile editor

The profile editor edits:

| Setting | What it controls |
|---------|------------------|
| **Profile name** | Rename the profile — click **Save profile** to apply |
| **Roots & templates** | The root folders and, per root, which user templates are enabled (built-in templates are detected automatically and are not listed per root) |
| **Custom rules** | Which custom rules are enabled for this profile |
| **Exclusions** | One absolute path or relative pattern per line; excluded paths are skipped during scans and never cleaned |
| **Archive directory** | Profile override for the archive destination (empty = Settings default) |
| **Age threshold (days)** | Profile override for the staleness threshold (empty = Settings default) |
| **Allow permanent deletion for this profile (opt-in)** | Enables the **Delete permanently** decision for this profile |
| **Protected-content screening level** | Balanced or Paranoid — see [Safety Model](safety.md#protection-levels) |

The editor closes when **Save profile** succeeds.

![Edit profile window with numbered callouts](images/profile-editor.png)

1. **Profile name** — rename the profile; the name appears in the profile picker on the main window.
2. **Roots & templates** — scan roots and, per root, which user templates are enabled; built-in templates are detected automatically.
3. **Custom rules** — tick which settings custom rules apply to this profile.
4. **Exclusions & archive** — excluded paths/patterns, the archive directory override and the profile age threshold.
5. **Age threshold and permanent-deletion opt-in** — profile-level overrides: the staleness threshold, whether **Delete permanently** is allowed for this profile, and the protected-content screening level.
6. **Status and actions** — the last save result on the left; **Save profile** commits, **Close** leaves without saving.

## Roots

A root is an absolute folder path to scan. Roots can be added and removed directly in the sidebar (**Add root…**, **Remove root**) or in the profile editor.

Root rules:

- **Nested roots are collapsed.** When a profile loads, a root inside another configured root is removed in favour of the broader root.
- **A root inside another configured root cannot be added** — the broader root already covers it.
- **Adding a broader root removes the narrower roots it contains** — with a clear summary instead of two overlapping scans.
- **Configured roots themselves are never deleted** — only candidate folders discovered beneath them.
- **Broad roots warn.** A drive root, the user profile (or a folder containing it), a mixed personal archive (more than 20 top-level folders and more than 30 loose files) and an unreadable root each produce a warning shown above the findings — narrow the root when you see one.

## Where profiles are stored

Profiles, user templates, custom rules, settings, sessions, history and logs are plain files under `%LOCALAPPDATA%\DevCleaner\`:

| Path | Contents |
|------|----------|
| `settings.json` | General settings |
| `templates\` | User templates (built-in templates are read-only resources shipped with the app) |
| `rules\` | Custom rules |
| `profiles\` | Profiles |
| `sessions\` | Saved scan sessions — one JSON file per profile (configurable in Settings) |
| `history\` | Cleanup history — one JSON-lines file per run |
| `logs\` | Rolling log files |

To keep everything in a specific directory — for a portable or isolated run — start DevCleaner with:

```batch
DevCleaner.exe --data-dir D:\DevCleanerData
```
