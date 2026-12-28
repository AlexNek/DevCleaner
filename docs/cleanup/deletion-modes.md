# Deletion Modes

Cleanup executes only the decisions you made. Each mode has different consequences — the confirmation window states them before anything runs.

## Recycle Bin — the default

- The item is sent to the Windows Recycle Bin and can be restored from it
- A failed recycle is reported as a failure — DevCleaner never falls back to permanent deletion
- Recycled volume does not necessarily free disk space immediately

## Move to Archive

- Items are moved to a user-configured archive directory — per profile, or the Settings default
- The relative path is preserved under a per-root folder, so you can find anything again
- The archive directory is automatically excluded from discovery scans, so archived items are never re-discovered
- The archive directory must be outside every scanned root; a nested archive inside a scanned root is refused unless it is explicitly excluded
- **Collisions are skipped, never overwritten** — if the destination already exists, the item is skipped and reported
- A finding is archived as a whole or not at all — no partial moves
- **Space honesty** — a move within the same volume reorganizes but does not free disk space; the UI labels same-volume moves as reorganizing rather than freeing space
- Every move is recorded in local history with source, destination, time, size and outcome

## Delete permanently — opt-in

- Available only when the profile enables **Allow permanent deletion for this profile (opt-in)** in **Edit profile…**
- Requires the separate acknowledgment checkbox in the confirmation window
- Permanently deleted items do not go to the Recycle Bin and cannot be recovered

## Failure handling

- **No forced unlocks** — locked or in-use files are reported per item; processes are never terminated and permissions are never elevated
- **Per-item results** — a failed or skipped item is recorded with its reason; the rest of the plan continues
- **No rollback** — a partial failure never undoes items that already succeeded
- **Cancellation** — stopping a run stops further work without undoing completed items; items cancelled before processing stay marked and actionable

See [Cleanup Confirmation](confirmation.md) and [History & Reports](../history-and-reports.md).
