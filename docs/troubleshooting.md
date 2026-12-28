# Troubleshooting

## No findings, or a folder I expected is missing

A folder is reported only when its template matches **and** its project markers are present beside it (or above it, for templates scoped to any descendant). Check in this order:

- **Markers** — is the confirming project file there? For example `bin`/`obj` need a `*.csproj` beside them, `node_modules` needs `package.json`, `site` needs `mkdocs.yml`
- **Hidden template** — check **Settings… → Visible templates**; hidden templates are skipped during scans
- **Generic output folder without evidence** — `dist`, `out`, `build` and `artifacts` are reported only when their contents show generated build output, or a project build configuration declares the folder as its output directory. Hand-authored folders and vendored third-party assets are deliberately not reported — see [Built-in Templates](templates-and-rules/built-in.md#build-output-evidence-for-generic-folders)
- **Dependency folder suggested Keep** — Python virtual environments and legacy NuGet `packages` are matched but suggested **Keep**. They appear in the table; they are simply not marked for action
- **`.vs` is never reported** — it holds IDE options that are not regenerated, so DevCleaner ignores it by design
- **Excluded** — the path may match a profile exclusion or the archive directory
- **Nested inside another candidate** — a folder inside an outer finding is covered by that finding
- **Fresh scan needed** — after changing roots, templates, rules, exclusions, the age threshold or the protection level, rescan

## A finding is Blocked

| Warning | Meaning | What to do |
|---------|---------|------------|
| **Blocked: protected content** | The folder contains version-control metadata, project/solution files, or source files — see the warning text for the file that triggered it | Inspect the folder in [Investigate](findings/investigation.md). If the project files are expected package content inside a dependency store, switching the profile to **Balanced** may unblock it — rescan afterwards |
| **Blocked: reparse point** | The folder contains a junction or symbolic link; uncertain targets are skipped | Inspect the folder; DevCleaner will not act through links |
| **Unconfirmed: …** | The project markers for the matched template were not found | Confirm the folder really is build output — or add a [custom rule](templates-and-rules/custom-rules.md) that matches this layout |
| **Mixed content** / **No build output recognized** | A generic folder did not prove it holds generated output | Read the warning; if it is genuinely build output, leave it or remove the folder by hand |

Blocked findings can never be marked for cleanup, and a change of protection level only takes effect after a rescan.

## A finding is Inaccessible

The folder could not be read during scanning (usually access denied). Inaccessible findings cannot be acted on. Fix the permissions or run on an account that can read it, then rescan.

## Cleanup skipped or failed items

Outcomes are listed in **History** with the reason in **Notes**:

| Reason | Meaning |
|--------|---------|
| **Candidate changed since scanning** | Size, file count or last-write time changed, or the folder vanished — rescan and decide again |
| **Candidate is excluded** | A profile exclusion or the archive directory now covers the path |
| **Blocked: protected content / reparse point found during revalidation** | New protected content or a link appeared after scanning — the candidate is skipped, nothing is partially cleaned |
| **Archive destination already exists** | Archive collisions are skipped, never overwritten — rename or remove the existing archive folder |
| **Archive directory refused: …** | The archive location is invalid — see below |
| **No archive directory is configured** | Set a default archive directory in **Settings… → General**, or per profile |
| **Failed: …** | Usually a file locked by another process or insufficient rights. DevCleaner does not force unlocks; close the holding program and rescan |

## The archive directory is refused

The confirmation window and history name the exact reason. Typical cases:

- **Not an absolute path** — enter a full path such as `D:\DevCleanerArchive`
- **A filesystem root** — choose a folder, not a drive root
- **The scanned root itself or a parent of it** — the archive must not contain a root
- **Inside a scanned root but not excluded** — add the archive folder to the profile exclusions or choose a location outside every root
- **Not configured** — set it in **Settings… → General → Default archive directory** or in the profile editor

A same-volume archive does not free disk space; it only reorganizes files. The confirmation window tells you when that applies.

## Delete permanently is not available

Permanent deletion is opt-in per profile. Open **Edit profile…** and enable **Allow permanent deletion for this profile (opt-in)**, save, and run cleanup again. Even then the confirmation window requires the separate acknowledgment checkbox; without it, permanent items are skipped.

## Staleness looks wrong

Staleness compares a folder's last-write time with the **age threshold**: the Settings default **1095 days** (3 years) unless the profile overrides it. A threshold of `0` disables staleness entirely. A stale non-build folder is suggested for **Move to Archive** instead of Recycle Bin.

## Changing a setting has no effect yet

Most settings affect scanning. After editing roots, templates, rules, exclusions, the age threshold or the protection level, run a new scan. The profile's saved session is reused when the discovery-affecting settings are unchanged.

## Scans are slow or warnings appear above the findings

A very broad root — a drive root, your user profile or a folder containing it, or a mixed personal archive — produces a broad-root warning and a slow scan. Choose narrower roots: the parent folder of your code repositories is usually the right size. See [Profiles & Roots](profiles-and-roots.md#roots).

## Installation: "Windows protected your PC" / Unknown publisher

Microsoft Defender SmartScreen shows this dialog on first run of the setup wizard or the standalone MSI because the installers are not code-signed — the publisher is listed as **Unknown publisher**. It is not a sign of unsafe software. Click **Run anyway** (on some Windows versions, expand **More info** first). See [Installation](getting-started/installation.md#install).

## Updates

- **"No update feed URL is configured."** — the `Update:Url` entry in `appsettings.json` beside the executable is blank (or `Update__Url` was set empty), so this build does not check for updates; restore the feed URL or reinstall. See [Auto-Update](auto-update.md#update-feed-configuration)
- **Update fails** — disk space, permissions, antivirus and network failures are described in the banner with a **Retry** button

## Logs and data folder

Logs are written daily to `%LOCALAPPDATA%\DevCleaner\logs\` and kept for 14 days. Settings, profiles, sessions and history live beside them — see [Where profiles are stored](profiles-and-roots.md#where-profiles-are-stored). Use `--data-dir <path>` to isolate a run in a different folder.
