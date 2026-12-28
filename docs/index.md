# DevCleaner User Manual

<div class="grid cards" markdown>

- :material-download: **[Installation](getting-started/installation.md)** — Download and install DevCleaner
- :material-rocket-launch: **[First Cleanup](getting-started/first-cleanup.md)** — Scan a project folder and clean your first artifacts
- :material-folder-cog: **[Profiles & Roots](profiles-and-roots.md)** — Manage what DevCleaner scans
- :material-magnify: **[Scanning](scanning.md)** — How discovery mode finds candidates without changing anything
- :material-format-list-bulleted: **[Review Overview](findings/overview.md)** — KPIs, folder tree, warnings and the findings table
- :material-chart-bar: **[Charts](findings/charts.md)** — Space by template and decisions at a glance
- :material-scale-balance: **[Decisions](findings/decisions.md)** — Keep, Exclude, Archive, Recycle Bin, Delete permanently
- :material-eye: **[Investigation](findings/investigation.md)** — See why a folder was flagged before deciding
- :material-broom: **[Cleanup](cleanup/confirmation.md)** — Confirmation, deletion modes, pause and resume
- :material-file-document: **[Built-in Templates](templates-and-rules/built-in.md)** — What DevCleaner recognizes and how it confirms it
- :material-shield-check: **[Safety Model](safety.md)** — What is protected and why nothing happens without you
- :material-information-outline: **[Troubleshooting](troubleshooting.md)** — Common issues and solutions

</div>

## What is DevCleaner?

DevCleaner is a Windows desktop utility that finds reproducible development artifacts — `bin`, `obj`, `node_modules`, build caches, test results, Python caches, and more — beneath the root folders you configure, and lets you decide what to do with each one. No project has to be opened and no source file is ever touched.

Its guiding principle is simple: **discover broadly; investigate what matters; decide per finding; act only on explicit decisions.**

## The main window

![DevCleaner main window with numbered callouts](images/main-window.png)

The numbered callouts are explained under [The Main Window](getting-started/main-window.md#at-a-glance).

## Why not delete by hand?

| Problem | Deleting by hand | DevCleaner |
|---------|-----------------|------------|
| Which folders are build output? | Guess by name — a folder called `build` may hold hand-maintained files | Marker-confirmed templates, plus content evidence for generic names (`dist`, `out`, `build`, `artifacts`) |
| Is it safe to delete? | Hope nothing important is inside | Protected-content screening — version-control metadata and project/solution/source files block the finding |
| Did I already clean that? | No record | Local history with HTML and CSV export |
| Recycle Bin or permanent? | Whatever the command did | Recycle Bin is the default; permanent deletion is opt-in with a separate acknowledgment |
| Where did that folder go? | Gone | Archive moves keep the relative path; history records every outcome |
| How much space will I free? | Add up guesses | Measured sizes; same-volume moves are labeled as reorganizing rather than freeing space |

## System Requirements

- Windows 10 or Windows 11 (x64)
- No .NET runtime needed — ships self-contained
- Admin rights are required for installation only (per-machine install under `C:\Program Files\DevCleaner`); the application itself runs as your normal user
