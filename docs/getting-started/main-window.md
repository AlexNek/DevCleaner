# The Main Window

The main window has a command toolbar at the top, an update banner when an update is available, a profile sidebar on the left, the **Findings** and **History** tabs on the right, and a status bar at the bottom.

## At a glance

![DevCleaner main window with numbered callouts](../images/main-window.png)

1. **Toolbar** — Scan, Pause / Cancel, **Clean up marked (9)…**, Settings…, Documentation and About.
2. **Safety reminder** — *Nothing changes until you confirm cleanup*.
3. **Profile sidebar** — active profile picker, New / Delete / Edit profile…, scan roots with **Add root…**, and the root / custom-rule / exclusion summary.
4. **Findings and History tabs** — the review workspace and the local cleanup history.
5. **KPI tiles** — findings (count and size), eligible, marked for action, and stale (not modified in 3+ years).
6. **Filters** — root, template, decision, status, age, minimum size, text search and **Reset filters**.
7. **Bulk actions and view switch** — Select all listed rows, Mark all eligible, Reset listed rows to Keep, **Set selected:** Move to Archive / Recycle Bin / Delete permanently / Exclude / Keep, and the **Charts / Table** switch.
8. **Overview by folder** — folder tree with rolled-up counts and sizes per project; selecting a node filters the findings on the right.
9. **Warnings banner** — a summary of findings with warnings plus clickable warning-category chips (here: `Blocked: protected content — 1`).
10. **Findings table** — one row per finding: Path, Template, Size, Files, Age, Decision, Status, Warnings, Notes, and per-row **Investigate** / **Open containing folder** actions.
11. **Summary strip** — findings listed vs. total, rows selected, marked-for-action total, and the note that nested findings are never counted twice.
12. **Status line** — result of the last action or scan, with guidance on what to review next.

## Toolbar

From left to right:

| Button | What it does |
|--------|--------------|
| **Scan** | Scans the active profile roots. Disabled while a scan or cleanup is running |
| **Pause / Resume** | Pauses the cleanup between items (the current item finishes first) or resumes it |
| **Cancel** | Cancels the running scan or cleanup — the current item finishes first |
| **Clean up marked (N)…** | Opens the cleanup confirmation for every finding marked **Move to Archive**, **Recycle Bin** or **Delete permanently**. The button shows how many findings are marked; it reads **Resume cleanup (N)…** when remaining marked findings were left from an interrupted run |
| **Settings…** | Opens the settings dialog — general defaults, visible templates, templates and custom rules |
| **Documentation** | Opens the DevCleaner user manual in your browser |
| **About** | Version, documentation and repository links, and update check |

On the right side of the toolbar a shield notice reminds you: **Nothing changes until you confirm cleanup**.

## Update Banner

When an update is available, a non-blocking **Update available** banner appears below the toolbar with **What's new**, **Update**, and — on failure — **Retry** and **Dismiss**. Nothing is downloaded until you choose **Update**. See [Auto-Update](../auto-update.md).

## Profile Sidebar

The sidebar manages the active profile:

- **Profile** dropdown — selects the active profile
- **New profile**, **Delete profile**, **Edit profile…** — profile management; the editor renames the profile and edits its roots, user templates, custom rules, exclusions, archive directory, age threshold, permanent-deletion opt-in and protected-content screening level
- **Roots** — the folders the active profile scans, each with a **Remove root** action; **Add root…** adds a folder; a count summary and status message appear below the list

See [Profiles & Roots](../profiles-and-roots.md) for details.

## Tabs

- **Findings** — the review workspace: KPI strip, filters, action toolbar, chart overview or folder tree with the findings table, and a summary strip. See [Review Overview](../findings/overview.md)
- **History** — every cleanup run recorded locally, with HTML and CSV export. See [History & Reports](../history-and-reports.md)

The main window appears immediately on startup. A lightweight loading placeholder is shown while settings, profiles and the saved session of the active profile load in the background.

## Status Bar

From left to right:

- An animated spinner while discovery is indeterminate
- A determinate progress bar while analyzing candidates or cleaning up
- The elapsed time, shown live during both scan and cleanup (paused time excluded)
- The current status text — for example the scan duration when a scan completes or is cancelled

Both indicators are hidden when idle.
