# Settings

**Settings…** in the toolbar opens the settings dialog with four tabs: **General**, **Visible templates**, **Templates** and **Custom rules**.

![Settings dialog — General tab with numbered callouts](images/settings.png)

1. **Tabs** — General, Visible templates, Templates and Custom rules.
2. **Default age threshold (days)** — findings older than this are marked stale; `0` disables staleness; a profile can override it.
3. **Default archive directory** — used when the active profile sets none; must be outside every scanned root and inside the configured exclusions.
4. **Discovery session storage directory** — where scan findings, warnings and pending decisions are saved between runs (one JSON file per profile); empty uses `%LOCALAPPDATA%\DevCleaner\sessions`.
5. **History retention (runs)** — how many of the most recent cleanup runs local history keeps.
6. **Save settings** — applies the changes.
7. **Close** — dismisses the dialog.

## General

| Setting | Meaning |
|---------|---------|
| **Default age threshold (days)** | Findings older than this are marked stale. `0` disables staleness. A profile can override this value |
| **Default archive directory** | Used when the active profile sets no archive directory. It must be outside every scanned root and inside the configured exclusions; archive moves keep the root folder name and relative path |
| **Discovery session storage directory** | Where scan findings, warnings and pending decisions are saved between runs (one JSON file per profile). Leave empty for `%LOCALAPPDATA%\DevCleaner\sessions`. Pick a folder on another drive to keep these files off `C:` — existing files are not moved automatically |
| **History retention (runs)** | How many of the most recent cleanup runs local history keeps; older runs are dropped. Default is 200. History stays on this machine |

Click **Save settings** to apply.

## Visible templates

A checklist of every built-in template. Unchecked templates are skipped during scans; all built-in templates are visible by default. Use **Show all** / **Hide all** to toggle in bulk, and **Save visible templates** to apply.

## Templates

The left list holds built-in and custom **user templates**. Actions: **New**, **Duplicate**, **Delete**.

Built-in templates are read-only — duplicate one to create an editable user copy; built-ins are never modified or deleted. A user template can be edited:

| Field | Meaning |
|-------|---------|
| **Name**, **Description** | Shown in the table and the Investigate window |
| **Candidate directory names** | Comma-separated folder names the template matches |
| **Marker patterns** | Comma-separated project files that confirm a match; empty means self-confirming |
| **Excluded directory names** | Comma-separated names never matched |
| **Scope** | Direct child of a project folder, or any descendant inside a project |
| **Suggested decision** | The decision suggested for confirmed matches (Recycle Bin, Move to Archive, or Keep) |
| **Build artifact (regenerable output)** | Marks the template as regenerable build output — a confirmed match protects only version-control metadata |
| **Dependency folder (package sources are expected)** | Package sources and package-shipped MSBuild `.props`/`.targets` files are treated as expected content |
| **Generated output** | Confirmed matches protect version-control metadata only |
| **Requires build-output evidence** | Hand-authored-only folders are not reported |
| **Rule warning** | Caution shown when investigating a finding |
| **Consequence of removal** | What happens if the folder is removed |

User templates are opt-in per root: they appear as checkboxes on each root in **Edit profile… → Roots & templates**; built-in templates are not listed there because they are detected automatically. Template checkboxes are listed alphabetically by name. Changes reload on the next scan.

![Settings dialog — Templates tab with numbered callouts](images/settings-templates.png)

1. **Template list** — built-in templates (read-only) and your custom user templates; select one to inspect it.
2. **Read-only note** — duplicate a built-in to create an editable user copy; built-ins are never modified or deleted.
3. **Name and Description** — shown in the findings table and the Investigate window.
4. **Candidate directory names and Marker patterns** — the folder names the template looks for and the project files that confirm a match (empty markers = self-confirming).
5. **Scope, Suggested decision and Excluded directory names** — where the rule applies, what decision a confirmed match starts with, and folder names it never matches.
6. **Flags** — build artifact, dependency folder, generated output and requires build-output evidence; they drive suggestions and warnings.
7. **Rule warning** — caution shown when investigating a finding matched by this template.
8. **New / Duplicate / Delete** — create a user template, copy the selected built-in into an editable user template, or delete a user template.

## Custom rules

See [Custom Rules](templates-and-rules/custom-rules.md).
