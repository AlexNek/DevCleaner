# Pausing & Resuming

A cleanup run can be interrupted safely — at any point the current item finishes first, and nothing is half-done.

## Pause

Click **Pause** in the toolbar during a cleanup run. The current item finishes first, and the status bar reports when the run actually holds between items. Click **Resume** to continue. Paused time is excluded from the elapsed-time display.

## Cancel

Click **Cancel** to stop a scan or cleanup.

- For a cleanup, the current item finishes first and no further items are started
- Completed items are not undone
- Cancellation works while paused too
- Items cancelled before processing remain marked and actionable, so the remaining findings can be cleaned in a later run without rescanning

## Closing the application during cleanup

Closing DevCleaner during a cleanup stops it safely after the current item. The processed items are written to local history and the session, and the remaining marked findings are restored on the next launch.

When you reopen the application, the toolbar offers **Resume cleanup (N)…** for the remaining items:

- It continues the remaining items directly, without asking for confirmation again
- The exception is a selection that includes opt-in **Delete permanently** — that still requires the separate acknowledgment

## Scan interruption

**Cancel** during a scan stops after the current folder and reports the scan duration and the number of findings discovered. Findings and warnings discovered up to that point remain available for review.
