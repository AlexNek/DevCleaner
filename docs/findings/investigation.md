# Investigation

The **Investigate** window shows *why* a finding was flagged and what is inside it — without changing anything. Open it from a row's **Investigate** action or the row context menu.

![Investigate window with numbered callouts](../images/investigation.png)

1. **Finding header** — folder path, suggested action, the rule and confirming marker, size / file count / age / last write, and the consequence of removal.
2. **Details** — expand for the rule description and cautions, the checks that passed, root, project, parent candidate, current decision and status.
3. **Contents / Largest files tabs** — browse the folder's contents or list its largest files.
4. **Navigation row** — Up, Refresh, Open in Explorer and the current path.
5. **Contents table** — entries with Name, Kind, Size, Files, Age and Last write; per-entry actions open an entry or its containing folder.
6. **Exclude (false positive)** — the only action for the finding: records a profile decision so the folder is skipped in future scans; nothing is deleted or moved.
7. **Close** — dismisses the window without changing anything.

## Header

- **Folder path** and a hint that a false positive can be excluded below
- **Suggested action** — and the current decision when it differs
- **Rule** that matched, with its confirming marker
- **Evidence** sentence — for generic output folders, the build-output evidence behind the match
- **Warnings** in plain language (unconfirmed match, incomplete size, blocked protected content, reparse point, mixed content, unverified output evidence)
- **Stats** — size, file count and age
- **Consequence of removal** — what happens if the folder is removed (hidden for empty folders)

The collapsed **Details** section shows:

- Rule description and rule caution
- The checks that passed (no protected content, no reparse points, complete size measurement)
- Root path, project, parent candidate
- Current decision and status

!!! note "Template cautions appear here once"
    Template cautions — such as `node_modules` or `vendor` re-downloads needing network access, legacy NuGet `packages` folders whose packages may no longer be downloadable, and `.dmp` crash dumps in `TestResults` — are recorded as the template's description and removal consequence and shown in the Details section. They are not repeated as warnings on every finding.

## Contents tab

Browse the folder's contents:

- **Up**, **Refresh**, **Open in Explorer**, and the current path
- Entries table: **Name**, **Kind**, **Size**, **Files**, **Age**, **Last write**
- Per-entry actions: **Open** (opens the folder or file) and **Open containing folder**

## Largest files tab

Click **Find largest files** to list the folder's largest files with **Path**, **Size**, **Age**, **Last write**, and actions to open a file or its containing folder.

## Exclude (false positive)

The window offers one action for the open finding: **Exclude (false positive)** marks the finding **Exclude** (persisted to the profile) and closes the window. It is skipped in future scans.

!!! info "Investigation never changes files"
    The window performs no file actions — folders are only removed or archived from the main window's confirmed cleanup.
