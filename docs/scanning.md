# Scanning

DevCleaner's **discovery mode** scans the roots of the active profile without modifying anything. It lists and measures; it never deletes, moves or archives during a scan.

## How a scan works

1. **Listing** — each directory is listed in a single pass.
2. **Parallel probing** — each breadth-first level is probed in parallel, while results are processed in a stable order so the findings list does not jump around.
3. **Incremental findings** — findings appear in the **Findings** tab while the scan runs. Size, file count and last-write age are measured asynchronously and fill in as they become available.
4. **Cancellation** — **Cancel** stops the scan after the current folder finishes. The status message reports the scan duration and how many findings were discovered, and says the scan was cancelled.

Unreadable folders are reported as warnings without stopping the scan.

## Listing cache

The discovery listing of the previous scan is reused for directories whose contents have not changed since — sizes, file counts and ages are always measured fresh. The saved listing is discarded when:

- the roots change,
- exclusions or archive settings change,
- the project marker patterns change, or
- the profile is deleted.

Editing templates, warnings or rules without changing project marker patterns does not force a full re-listing.

## Status bar

While a scan runs the status bar shows:

- an animated spinner while discovery is indeterminate,
- a determinate progress bar while candidates are analyzed,
- the elapsed time (paused time excluded),
- the current status text.

The completion message states the scan duration and how many findings have a Recycle Bin or Archive suggestion — review each finding before deciding.

## Nested and broad roots

- A configured root nested inside another configured root is skipped with a warning instead of being scanned twice.
- Overly broad roots (drive root, user profile, mixed personal archive) produce a warning above the findings. Narrowing the root usually shortens the scan and reduces unrelated matches.

## Saved scan sessions

Scan findings, warnings and pending decisions are saved per profile as one JSON file and restored on the next launch. The scan duration is stored with the session and shown when it is restored.

- **Scan** again replaces the saved session.
- Deleting a profile removes its session.
- The storage folder can be changed in **Settings… → General → Discovery session storage directory** (default `%LOCALAPPDATA%\DevCleaner\sessions`). Pointing it at another drive keeps session files off the system drive; existing files are not moved automatically.

!!! note
    The main window appears immediately on startup and loads the saved session in the background, showing a lightweight loading placeholder until the findings are ready.
