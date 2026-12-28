# History & Reports

Every cleanup run is recorded locally in the **History** tab. No account, cloud connection or telemetry is involved.

![History tab with numbered callouts](images/history-and-reports.png)

1. **History tab** — switches from the Findings workspace to the local cleanup history.
2. **Toolbar** — Refresh, Delete selected run, Clear history, Export HTML… and Export CSV… for the selected run.
3. **Runs list** — every recorded cleanup run with Started, Profile, Entries, Outcomes and Size.
4. **Run outcome summary** — per-outcome counts for the run (recycled, archived, removed, skipped, failed, cancelled).
5. **Entries of the selected run** — each item acted on, with candidate path, source template or rule, decision, outcome, size and file count.
6. **Notes column** — the archive destination for moved items, or the reason a skipped item was left alone (for example “The target changed since scanning”).

## Runs list

The top table lists recorded runs:

| Column | Contents |
|--------|----------|
| **Started** | When the run began (local time) |
| **Profile** | The profile that ran it |
| **Entries** | Number of items acted on |
| **Outcomes** | Counts per outcome |
| **Size** | Total size of the acted items |

Toolbar actions:

- **Refresh** — reload the list
- **Delete selected run** — remove the selected run from history
- **Clear history** — remove all runs
- **Export HTML…** / **Export CSV…** — export the selected run to a path you choose

## Entries of the selected run

The lower table shows every item of the selected run:

| Column | Contents |
|--------|----------|
| **Time** | When the item was processed |
| **Candidate** | The folder path |
| **Source** | The template or rule that matched |
| **Decision** | The decision the item was cleaned with |
| **Outcome** | Recycled, Moved, Removed, Skipped, Failed, Cancelled |
| **Size**, **Files** | Measured size and file count |
| **Notes** | Outcome details — for example the archive destination, or why an item was skipped or failed |

## Storage and retention

- History lives under `%LOCALAPPDATA%\DevCleaner\history\` — one JSON-lines file per run with a run index
- The default retention keeps the last **200 runs**; change it in **Settings… → General → History retention (runs)**
- Logs are written daily to `%LOCALAPPDATA%\DevCleaner\logs\` and kept for 14 days

Use `--data-dir <path>` to store settings, profiles, sessions, history and logs in a different directory.
