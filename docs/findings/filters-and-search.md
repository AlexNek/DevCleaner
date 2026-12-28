# Filters & Search

The filter card narrows the findings table and the charts to what you want to review. Filters combine — a row must satisfy every active filter to be listed.

| Filter | Options | Notes |
|--------|---------|-------|
| **Root** | All roots, plus each scanned root | Options follow the findings; the selection survives a live scan |
| **Template** | All templates, plus each template or rule name in the findings | Options follow the findings; the selection survives a live scan |
| **Decision** | All decisions, plus Keep, Exclude, Move to Archive, Recycle Bin, Delete permanently | Use it to find findings still at each decision — for example Keep-suggested findings to review |
| **Status** | All statuses, plus Discovered, Blocked, Excluded, Inaccessible, Recycled, Archived, Removed, Skipped, Failed, Cancelled | |
| **Age** | All ages, Stale (older than threshold), Not stale | Staleness uses the active age threshold |
| **Min MB** | Number | Lists findings whose measured size is at least this many megabytes |
| **Search** | Text | Matches path, project path, template name and warning text |

**Reset filters** clears every filter, the minimum size, the search text and any warning chip filter.

## Warning chip filter

In the group header, clicking a **Warnings** category chip filters the table to findings carrying that warning category. The active filter is named next to a **Clear warning filter** button. Warning categories:

- **Blocked: protected content**
- **Blocked: reparse point**
- **Mixed content**
- **No build output recognized**
- **Unconfirmed** — a custom-rule or user-template match in a folder that has no confirming project marker
