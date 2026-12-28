# First Cleanup

This walkthrough takes a folder of projects from an initial scan to a confirmed cleanup in a few minutes — without deleting anything automatically.

## 1. Choose a profile

In the sidebar, pick an existing profile or click **New profile**. A profile groups the roots to scan with their settings — see [Profiles & Roots](../profiles-and-roots.md).

## 2. Add a root folder

Click **Add root…** and select a folder that contains your projects (for example `D:\Projects`). Avoid drive roots and your whole user profile — DevCleaner warns when a root is overly broad.

!!! tip "Narrow roots scan faster"
    A root that contains only project folders produces fewer unrelated matches and a much shorter scan than a drive root.

## 3. Scan

Click **Scan** in the toolbar. Discovery lists and measures folders without modifying anything. Findings appear incrementally while the scan runs, with size, file count and age appearing as they are measured. Progress and elapsed time are shown in the status bar, and **Cancel** stops the scan after the current folder.

## 4. Review the findings

When the scan completes, the **Findings** tab shows the chart overview first — space by template and a decision donut. Switch to **Table** in the action toolbar to open the folder tree and findings table:

- Click a folder group in **Overview by folder** to scope the table to that folder and its descendants
- Click one of the **Warnings** chips in the group header to filter the table to findings with that warning
- Right-click a row (or use its action icons) and choose **Investigate** to see why the folder was flagged, what is inside it and its largest files

## 5. Decide

Nothing is acted on until you set decisions:

- **Per row** — choose a decision from the row's **Decision** list: Keep, Exclude, Move to Archive, Recycle Bin or Delete permanently
- **Bulk** — select rows in the table and use **Set selected: …** in the action toolbar
- **Quick start** — **Mark all eligible** sets the suggested decision on every eligible finding currently listed; findings that keep their default stay at **Keep**

Every finding starts at **Keep**. See [Decisions](../findings/decisions.md) for exactly what each decision means.

## 6. Clean up

Click **Clean up marked (N)…**. The confirmation window shows:

- The planned actions per mode (archive, recycle, permanent) and the total measured size
- The archive destination and any space note or validation error
- Warnings for the selected findings
- A separate acknowledgment when **Delete permanently** is part of the selection

Review it, then click **Confirm cleanup**. Immediately before each item DevCleaner revalidates root containment, exclusions, reparse points, protected content and whether the target changed since scanning.

## 7. Check history

Open the **History** tab to see the run and every item's outcome — Recycled, Moved, Removed, Skipped, Failed or Cancelled. Export the selected run as an HTML or CSV report if you need a record. See [History & Reports](../history-and-reports.md).

!!! note "Your work survives restarts"
    Scan findings, warnings and pending decisions are saved per profile and restored on the next launch, so a scan can be reviewed and decided across days.
