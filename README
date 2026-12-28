# DevCleaner

**Discover broadly, delete only what you confirm** — a safe, local Windows cleaner for developer build artifacts and caches.

DevCleaner is a Windows desktop utility that finds reproducible development artifacts — `bin`, `obj`, `node_modules`, build caches, test results, Python caches, and more — scattered across your project folders, and lets you decide what to do with each one. No project has to be opened and no source file is ever touched.

Its guiding principle is simple: **discover broadly; investigate what matters; decide per finding; act only on explicit decisions.**

## At a glance

![DevCleaner main window with numbered callouts](docs/images/main-window.png)

1. **Toolbar** — Scan, Pause / Cancel, **Clean up marked (9)…**, Settings…, Documentation and About.
2. **Safety reminder** — *Nothing changes until you confirm cleanup*.
3. **Profile sidebar** — active profile picker, New / Delete / Edit profile…, scan roots with **Add root…**, and the root / custom-rule / exclusion summary.
4. **Findings and History tabs** — the review workspace and the local cleanup history.
5. **KPI tiles** — findings (count and size), eligible, marked for action, and stale (not modified in 3+ years).
6. **Filters** — root, template, decision, status, age, minimum size, text search and **Reset filters**.
7. **Bulk actions and view switch** — Select all listed rows, Mark all eligible, Reset listed rows to Keep, **Set selected:** Move to Archive / Recycle Bin / Delete permanently / Exclude / Keep, and the **Charts / Table** switch.
8. **Overview by folder** — folder tree with rolled-up counts and sizes per project; selecting a node filters the findings on the right.
9. **Warnings banner** — a summary of findings with warnings plus clickable warning-category chips (here: `Blocked: protected content — 1`).
10. **Findings table** — one row per finding: Path, Template, Size, Files, Age, Decision, Status, Warnings, Notes, and per-row **Investigate** / **Open containing folder** actions.
11. **Summary strip** — findings listed vs. total, rows selected, marked-for-action total, and the note that nested findings are never counted twice.
12. **Status line** — result of the last action or scan, with guidance on what to review next.

More annotated screenshots — charts, investigation, cleanup confirmation, settings, templates, custom rules, profile editor, history and About — are in the [user manual](https://alexnek.github.io/DevCleaner/).

## What it does

- **Discovery mode** scans one or more saved root folders without modifying anything. Findings appear incrementally while the scan runs, with size, file count and last-write age measured asynchronously.
- **Built-in templates** cover .NET/C# (`bin`, `obj` next to project files), JavaScript/TypeScript (`node_modules`), Python caches, Rust, Java/Gradle/Maven, C/C++, plus dozens of framework and toolchain output folders. A folder is only reported when its project marker confirms it — a folder that merely shares a name is ignored.
- **Investigation** shows *why* a folder was flagged, what is inside it, and its largest files, without ever modifying anything.
- **Decisions** are explicit per finding or in bulk: **Keep** (default), **Exclude**, **Move to Archive**, **Delete → Recycle Bin**, and opt-in **Delete permanently** (with separate acknowledgement).
- **Archive moves** preserve the relative path under a destination you configure, skip collisions, and honestly report same-volume moves as reorganization rather than freed space.
- **Cleanup** revalidates containment, exclusions, reparse points, protected content and whether the target changed since scanning, immediately before each action. Locked files are reported per item — no forced unlocks, no silent fallback to permanent deletion.
- **Local history and reports** — every run is logged locally as JSON-lines with HTML/CSV export. No account, no cloud, no telemetry.

## Safety model

- Version-control metadata (`.git`, `.hg`, `.svn`), project/solution/source files, configured roots and excluded paths are protected.
- A candidate containing protected content is blocked as a whole, never partially cleaned.
- Symlinks, junctions and other reparse points are skipped and never followed.
- The Recycle Bin is the default deletion mode; permanent deletion is opt-in and needs its own confirmation.
- Nothing is ever acted on without a decision you made — starting a scan never authorizes deletion.

## Tech stack

.NET 11 · WPF · WPF-UI (Fluent) · CommunityToolkit.Mvvm · Microsoft.Extensions.Hosting/DI · Serilog · LiveCharts2 · xUnit + FluentAssertions · GitVersion · GitHub Actions

## Status

In active development — see [CHANGELOG.md](CHANGELOG.md). Design documents live in [features/](features/).

## License

Compiled binaries are MIT-licensed. Source code is under the PolyForm Shield License 1.0.0 with an Open Source Exception — free for non-competing open source projects, commercial use requires a separate license. See [LICENSE](LICENSE).
