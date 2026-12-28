# Review Overview

The **Findings** tab is the review workspace. It contains a KPI strip, filters, an action toolbar, either the chart overview or the folder tree with the findings table, and a summary strip.

## KPI strip

Four cards summarize the findings in scope for the selected folder and filters:

| Tile | Meaning |
|------|---------|
| **FINDINGS** | Count and measured size of all listed findings |
| **ELIGIBLE** | Findings that are confirmed, fully measured, not blocked, still discovered, and suggested for **Recycle Bin** or **Move to Archive**. **Mark all eligible** only sets their suggested decision — it does not select table rows |
| **MARKED FOR ACTION** | Findings whose decision is **Move to Archive**, **Recycle Bin** or **Delete permanently**, with their size. Nothing is moved or deleted until you confirm **Clean up marked…** |
| **STALE — NOT MODIFIED N+ …** | Findings whose last write is older than the age threshold (the label spells out 3+ years, 6+ months, etc.). Stale non-build folders are suggested for **Move to Archive** instead of Recycle Bin |

Each tile has a tooltip explaining its exact rule.

## Filters

A filter card offers **Root**, **Template**, **Decision**, **Status**, **Age** (All ages / Stale / Not stale), **Min MB** and text **Search**, plus **Reset filters**. See [Filters & Search](filters-and-search.md).

## Action toolbar

| Action | What it does |
|--------|--------------|
| **Select all listed rows** | Selects every row currently listed in the findings table for the selected folder and filters — all listed rows, not only the rows in view — so a bulk decision applies to them |
| **Mark all eligible** | Marks every eligible finding listed with its suggested decision (Recycle Bin or Move to Archive) |
| **Reset listed rows to Keep** | Resets the decision of every finding listed back to **Keep**; excluded findings stay excluded |
| **Set selected: Move to Archive / Recycle Bin / Delete permanently / Exclude / Keep** | Sets the decision of the rows selected in the table. Disabled until rows are selected |
| **Charts / Table** | Switches between the chart overview and the folder tree with the findings table; the choice is remembered |

See [Decisions](decisions.md) for the rules that apply to bulk decisions.

## Folder tree — Overview by folder

The left pane is a folder tree with rollup counts and sizes:

- Single-child paths are compressed so deep folder chains stay readable
- Largest folders come first
- Selecting a node scopes the detail table (and the charts) to that folder and its descendants

## Group header

Above the table, the selected group header shows:

- The group title and a summary of findings, size, eligible and marked items
- Its warnings as **category chips** with finding counts — path-specific blocked details collapse into one category, and categories beyond the first two hide behind **Show all**
- Clicking a chip filters the rows to findings with that warning; **Clear warning filter** removes the filter

Warning categories are **Blocked: protected content**, **Blocked: reparse point**, **Mixed content**, **No build output recognized**, and **Unconfirmed** matches.

## Findings table

Columns:

| Column | Contents |
|--------|----------|
| **Path** | Full folder path |
| **Template** | The template or custom rule that matched |
| **Size** | Measured size |
| **Files** | File count |
| **Age** | Time since last write |
| **Decision** | Dropdown to set the decision per row |
| **Status** | Discovered, Blocked, Excluded, Inaccessible, Recycled, Archived, Removed, Skipped, Failed, Cancelled |
| **Warnings** | Warning badge; hover for the full text |
| **Notes** | Additional notes, if any |
| **Actions** | **Investigate** and **Open containing folder** |

Right-clicking a row also opens a context menu with **Investigate** and **Open containing folder** for that row.

## Summary strip

The strip below the table reports totals, listed rows, **rows selected** (a temporary selection), and **marked for action** with their size — so selection and decision are never confused. It also notes that nested findings are covered by their outer folder and never counted twice.
