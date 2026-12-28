# Decisions

A decision tells DevCleaner what you want to do with a finding. **Starting a scan never authorizes deletion** — every finding starts at **Keep**, and setting a decision never moves or deletes files. Files change only in the confirmed cleanup run (`Clean up marked…`).

## The five decisions

| Decision | Meaning |
|----------|---------|
| **Keep** | The default. Nothing happens to this finding |
| **Exclude** | False positive. Excluded from cleanup and skipped in future scans — the exclusion is persisted to the profile |
| **Move to Archive** | Moved to the archive directory during cleanup |
| **Recycle Bin** | Sent to the Windows Recycle Bin during cleanup — the default deletion mode |
| **Delete permanently** | Removed without recovery. Available only when the profile opts in, and cleanup requires a separate acknowledgment |

Choose a decision per row in the **Decision** column, or in bulk from the action toolbar.

## Suggested decisions

Suggestions are never applied automatically — you always decide. DevCleaner computes a suggested decision per finding:

| Situation | Suggested decision |
|-----------|-------------------|
| Confirmed template match with a Recycle Bin suggestion (for example .NET `bin`/`obj`, `node_modules`, build caches) | **Recycle Bin** |
| Confirmed match of a non-build-artifact folder that is **stale** | **Move to Archive** — preserves history, declutters the active root |
| Confirmed custom-rule match | **Move to Archive** when stale, otherwise **Recycle Bin** |
| Confirmed match of a Keep-suggested template (for example Python virtual environments, legacy NuGet `packages`) | **Keep** |
| Unconfirmed match (custom rule or user template without its project markers), blocked finding, or finding with warnings | **Keep**, with a warning shown |

Staleness is measured against the age threshold — the Settings default, or the profile override. A threshold of `0` disables staleness.

## Bulk actions

The action toolbar above the findings table acts on the findings **currently listed** for the selected folder and filters:

| Action | Scope |
|--------|-------|
| **Select all listed rows** | Selects every row currently listed — all listed rows, not only the rows in view |
| **Mark all eligible** | Sets the suggested decision on every eligible finding listed. It sets decisions; it does not select rows |
| **Reset listed rows to Keep** | Resets the decision of every listed finding back to **Keep**; excluded findings stay excluded |
| **Set selected: Move to Archive / Recycle Bin / Delete permanently / Exclude / Keep** | Sets the decision of the rows selected in the table. The buttons stay disabled until rows are selected |

Bulk-action rules:

- A finding marked **Keep** is **never** changed to **Recycle Bin** or **Delete permanently** in bulk. The bulk action reports it as denied with the reason; change such a finding individually from its row **Decision** list.
- Applying a bulk decision that the selected rows already carry reports that nothing changed, instead of appearing to do nothing.
- **Delete permanently** is available only for profiles with permanent deletion enabled.

!!! tip "Reviewing findings with no automatic suggestion"
    The **Decision** filter lists how many findings sit at each decision. Filter by **Keep** to find Keep-suggested findings (for example legacy NuGet `packages` folders) and correct them one by one.

## What the KPI tiles mean

- **ELIGIBLE** — confirmed, fully measured, not blocked, still discovered, and suggested for Recycle Bin or Move to Archive. Only these are touched by **Mark all eligible**.
- **MARKED FOR ACTION** — decisions **Move to Archive**, **Recycle Bin** or **Delete permanently**. The same count appears on the **Clean up marked (N)…** button.
- **Rows selected** in the summary strip is a temporary table selection — separate from decisions.
