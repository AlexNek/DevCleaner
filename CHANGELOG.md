# Changelog

All notable changes to DevCleaner are documented in this file.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed 

- **Installer unchanged on screen, internals rebuilt under automated tests** — the setup wizard, the update/repair/uninstall maintenance flow and the silent install path were restructured so installer behaviour is covered by tests that run without a real install. The screens, texts, choices, prompts and install, repair and uninstall behaviour are the same as before.
- **Application internals split into single-purpose services, behaviour unchanged** — the update-check, scan, file-enumeration, cleanup and archive code was decomposed into collaborators that each do one job, and the duplicated same-volume, archive-path and count-wording rules were collapsed to a single definition each. Scanning, cleanup, history, archiving and the update check look and work exactly as before.
- **Findings, investigation and About screens unchanged on screen, window internals split under automated tests** — the main window's view models were decomposed into single-purpose collaborators: the scan, cleanup, session-restore, profile-sync and startup workflows each have their own owner, the findings list, filters, folder tree, rollup counts and decision editing are separate from the view model that drives them, the investigation window's folder listing has its own, and the About dialog's states are now held by a view model instead of the window's code-behind. Chart colours come from the active theme rather than from a fixed palette, and the duplicated editor helpers (list parsing, select-after-replace) exist once. Every text, screen, choice, colour, confirmation and safety prompt, and the scan, investigation, decision and cleanup behaviour, are the same as before.
- **Scan progress and the scan/cleanup workflows rewired through injected collaborators, behaviour unchanged** — the scan and cleanup handlers now receive the archiving, broad-root and analysis pieces from the application's own service registration instead of constructing them, and the stage a scan reports while it runs is carried as a fixed set of values instead of matched text, so a misspelled or unknown stage can no longer be read as a real one. The progress line, the freed-space note in the cleanup confirmation, the root warnings, the scan results and every safety prompt look and behave exactly as before.

### Fixed

- **Installing an update during cleanup no longer interrupts it** — choosing **Update** while a cleanup run is active now closes the application through its normal safe shutdown, so the current item finishes and the run's recorded history is saved before the installer restarts the app.
- **Update checks now work out of the box** — the shipped app points at the GitHub Releases feed, so the startup check and the About dialog no longer report that no update feed URL is configured; the feed address can still be overridden with the `Update__Url` environment variable.
- **Faster, more responsive cleanup of large folders** — each item's pre-cleanup safety check no longer classifies folder contents it does not use, and recycling now goes through the modern Windows shell file operation instead of the legacy delete path, reducing cleanup time and CPU use. While an item is being processed the status line shows its path and, during recycling, the running item counts.
- **Setup no longer installs into a drive or share root** — a location such as `D:\` or `\\server\share` is now refused on the folder page with an explanation, because the application's files would sit beside everything else on the volume and the leftover-folder cleanup after an uninstall would aim at the whole volume. A drive written without its root separator (`D:`) is completed to `D:\` wherever the folder is used, so no folder listing, warning or delete ever addresses *the current folder on that drive* instead.
- **A failed update check now says so** — when the update check cannot reach the release feed at all, the About dialog reports `Could not check for updates: …` with the reason instead of sitting on "Checking for updates…" until the window is closed.
- **An item that will not open now gives the reason** — opening a folder, a file or a link that cannot be opened reports why in the status line (`Folder not found: …`, `File not found: …`, `Only http and https links can be opened.`) instead of doing nothing at all; the About dialog's repository and documentation links show the reason on their own status line even before any update check has run.

## [1.0.0] - 2026-12-28

First public release — a safe, local Windows cleaner for developer build artifacts and caches.

### Added

- **Discovery mode** — scans the root folders of the active profile without modifying anything.
  - Findings appear while the scan runs; size, file count and last-write age are measured in the background.
  - A scan can be cancelled between folders; findings and warnings found so far stay available.
  - Unreadable folders are reported as warnings without stopping the scan, and a configured root nested inside another root is skipped with a warning instead of being scanned twice.
  - A listing cache speeds up repeat scans of unchanged folders; sizes, file counts and ages are always measured fresh.
- **Built-in templates** — read-only rules that recognise build output, caches, test results and dependency folders. A folder is reported only when its project marker confirms it.
  - Covers .NET/C# (`bin`, `obj`), JavaScript/TypeScript (`node_modules`), Python caches, Rust, Java (Maven, Gradle, Eclipse, IntelliJ), C/C++, test results and Gradle project caches, plus frameworks and toolchains including Next.js, Nuxt, SvelteKit, Angular, Vite, Vue CLI, Astro, Docusaurus, Gatsby, Turborepo, Parcel, Jekyll, MkDocs, Sphinx, Expo, Dart/Flutter, Swift Package Manager, sbt, Clojure, Haskell, Dune, Elixir, Erlang, Zig, Unreal Engine, Godot, Terraform, AWS CDK, Serverless Framework, Firebase CLI, Netlify CLI, Cloudflare Wrangler, PHP Composer and Go `vendor`.
  - Generic names (`dist`, `out`, `build`, `artifacts`) need build-output evidence from the folder contents; folders with mixed content or no recognised output are flagged with a plain-language warning, and generic folders inside vendored third-party packages are not reported.
  - Dependency folders whose packages may no longer be downloadable (Python virtual environments, legacy NuGet `packages`) are suggested **Keep**; the Visual Studio `.vs` folder is never reported.
  - Individual templates can be hidden in Settings, and built-in templates can be duplicated into editable user templates without ever modifying the originals.
- **Custom rules and profiles** — named profiles group scan roots with their own exclusions, archive directory, age threshold, permanent-deletion opt-in and protected-content screening level.
  - Custom directory rules match an exact folder name or relative path and can require project markers.
  - Nested roots are collapsed to the broader root, and adding a broader root removes narrower roots it contains.
  - The active profile selector, roots and profile actions live in the main-window sidebar; the remaining profile settings are edited in the profile editor.
- **Review workspace** — the Findings tab combines KPI tiles (findings, eligible, marked for action, stale), filters (root, template, decision, status, age, minimum size and text search), a folder tree with rollup counts and warning category chips, and a details table with per-row actions.
  - A chart overview shows space by template and a decision breakdown; clicking a decision in the legend opens the table filtered to those findings. A Charts / Table switch remembers the chosen view.
  - Bulk actions (`Mark all eligible`, `Reset listed rows to Keep`, `Set selected: …`) act only on the findings currently listed.
- **Investigation** — a read-only window explains why a folder was matched: suggested action, rule and confirming marker, content evidence, warnings, size, file count, age and the consequence of removing it, plus the folder contents with the largest files first. Its only action is **Exclude (false positive)**, which records a profile decision.
- **Explicit decisions** — every finding starts at **Keep**; choosing **Keep**, **Exclude**, **Move to Archive**, **Recycle Bin** or opt-in **Delete permanently** never moves or deletes anything by itself.
  - Stale non-build folders are suggested **Move to Archive** instead of **Recycle Bin**.
  - Unconfirmed matches, blocked findings and findings with warnings are suggested **Keep** with a warning.
  - A finding marked **Keep** is never changed to **Recycle Bin** or **Delete permanently** in bulk; change it individually from its row.
- **Safe cleanup** — only the findings marked for action are cleaned, after one confirmation showing counts, estimated size, deletion mode, archive destination and warnings.
  - Immediately before each item, DevCleaner revalidates root containment, exclusions, reparse points, protected content and whether the target changed since scanning.
  - The Recycle Bin is the default; a failed recycle is reported and never falls back to permanent deletion. Locked files are reported per item with no forced unlocks.
  - A nested finding inside an outer folder that is also being cleaned up is handled with that folder and never double-counted.
- **Pause, resume and interrupted cleanup** — a cleanup run can be paused between items and resumed. Closing the app during cleanup stops safely after the current item; the remaining marked findings are restored on the next launch with a **Resume cleanup** action (the separate permanent-deletion acknowledgment still applies when it is part of the selection). Cancelling leaves unprocessed items marked for a later run without rescanning.
- **Archive moves** — move folders to a user-configured archive destination, preserving the root name and relative path. Collisions are skipped and never overwritten, and same-volume moves are labeled as reorganizing rather than freeing space.
- **Protection and safety model** — version-control metadata (`.git`, `.hg`, `.svn`), project/solution files, hand-authored source, configured roots and excluded paths are protected; a candidate containing protected content is blocked as a whole.
  - Protection follows the candidate type: confirmed generated output screens only version-control metadata, while dependency stores treat package sources and package-shipped `.props`/`.targets` files as expected content.
  - The per-profile screening level (**Balanced** by default, or **Paranoid**) controls project and solution files inside dependency stores.
  - Symlinks, junctions and other reparse points block the candidate and are never followed.
- **Local history and reports** — every cleanup run is recorded locally as a JSON-lines file with a run index and configurable retention (default 200 runs). Runs can be deleted, history cleared, and reports exported to HTML or CSV. Everything stays on the machine: no account, cloud connection, telemetry or database.
- **Persistent sessions** — the main window appears immediately and loads settings and the saved scan session in the background. Findings, warnings and pending decisions are restored per profile on the next launch, the session storage folder is configurable, and `--data-dir <path>` keeps all data in a chosen directory.
- **Fluent UI** — a shared Fluent theme with semantic colors, icons, card-based panels, styled tabs, data grids, status badges and decision colors across the main window and all dialogs, with an application icon in the taskbar, title bars and Explorer.
- **Version and auto-update** — the application version (GitVersion) is shown in the title bar and About dialog, which also offers a manual update check.
  - A silent check runs shortly after startup and offers a new version in a non-blocking banner instead of a modal dialog, downloading nothing until **Update** is chosen.
  - The installer is verified against the release's SHA-256 checksum, launched with `/passive /norestart /relaunch`, and DevCleaner relaunches after the update.
- **Windows installer and documentation** — a WiX-based installer provides a setup wizard (`DevCleaner-Setup-<version>.exe`) with a license agreement, Start menu and optional desktop shortcuts, per-machine install with update/repair/uninstall maintenance, and silent switches, plus a standalone MSI (`DevCleaner-<version>.msi`) for managed deployment. DevCleaner ships self-contained (no .NET runtime required), and a MkDocs Material user manual is published to GitHub Pages at https://alexnek.github.io/DevCleaner/ and linked from the main window toolbar and the About dialog.
- **Annotated screenshots** — numbered, callout-annotated screenshots of the main window, charts, history, investigation, cleanup confirmation, settings, templates, custom rules, profile editor and About dialog in the user manual and README.

[Unreleased]: https://github.com/AlexNek/DevCleaner/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/AlexNek/DevCleaner/releases/tag/v1.0.0
