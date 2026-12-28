# Safety Model

DevCleaner is built around one rule: **discover broadly; delete only explicitly selected and confirmed targets.** Every safeguard below is enforced by the app itself, not by convention.

## Core guarantees

- **Scanning never changes files.** A scan only reads directory listings and measures folders.
- **Investigation never changes files.** The Investigate window is read-only; its only action is **Exclude (false positive)**, which records a profile decision.
- **Nothing happens until you confirm cleanup.** Marking decisions — even **Mark all eligible** — only records intent. The confirmation window lists exactly what will happen, and each item is revalidated again as it is processed.
- **Every action is traceable** to a selected candidate and the template or rule that matched it, and is recorded in [History](history-and-reports.md).
- **Recycle Bin is the default.** Permanent deletion is opt-in per profile and requires a separate acknowledgment in the confirmation window.

## Protected content

A candidate containing protected content is **blocked as a whole — it is never partially cleaned**. Protected content is:

- **Version-control metadata** — `.git`, `.hg`, `.svn`, both as folders and as files (for example a `.git` file in a worktree). Always protected at every level and in every kind of candidate.
- **Project and solution files** — `.csproj`, `.vbproj`, `.fsproj`, `.vcxproj`, `.proj`, `.sln`, `.slnx`, `.props`, `.targets`
- **Hand-authored source files** (for folders that are not generated output or dependency stores) — C#, VB, F#, C/C++, Java/Kotlin/Scala/Groovy, Python, Rust, Go, Ruby, PHP, Swift, Objective-C, Lua, Razor/CSHTML, XAML and SQL files

What counts as protected depends on the kind of candidate and the profile's [protection level](#protection-levels):

| Candidate | What is screened |
|-----------|------------------|
| Confirmed generated build output (for example .NET `bin`/`obj`) | Only version-control metadata |
| Confirmed dependency store (for example `node_modules`) | Version-control metadata, plus project/solution files depending on the protection level; package-shipped `.props`/`.targets` files are expected package content |
| Anything else (caches, documentation output, custom-rule matches) | Full check — version-control metadata, project/solution files and source files |

Tool-generated files that share these extensions — NuGet restore outputs (`*.nuget.g.props`, `*.nuget.g.targets`), MSBuild generated sources (`*.g.cs`, `*.AssemblyInfo.cs`, `*.AssemblyAttributes.cs`) and `TemporaryGeneratedFile_*` — are never treated as protected content.

When a candidate is blocked, the finding shows a **Blocked: protected content** warning naming the file that triggered it, and the candidate cannot be marked for cleanup.

## Protection levels

Each profile chooses how strictly candidates are screened for project and solution files. The setting lives in **Edit profile… → Protected-content screening level**.

| Level | Behaviour |
|-------|-----------|
| **Balanced** (default) | Inside a confirmed dependency store (for example `node_modules` beside `package.json`), package-shipped project and solution files are expected package content and never block the finding. Outside dependency stores protection is unchanged |
| **Paranoid** | Project and solution files are protected wherever they appear, including inside dependency stores — a third-party package shipping a sample solution blocks the whole finding |

Version-control metadata and reparse points always block at both levels. The level is applied while scanning, so **rescan after changing it** — existing findings keep the warnings from the previous level.

## Reparse points

Junctions, symbolic links and other reparse points inside a candidate cause the finding to be blocked with a **Blocked: reparse point** warning. Reparse points are never followed during scanning or measuring, so DevCleaner never acts through a link onto content it did not scan. Version-control metadata folders are never traversed at all.

## Roots and containment

Before anything is moved or deleted, every item passes containment checks:

- The candidate must be an **absolute path strictly inside its configured root**
- A **filesystem root** is never a valid action target — and neither is a configured root itself
- Excluded paths, and any candidate that is or contains the **archive directory**, are skipped
- The candidate must still exist, must be readable, and must be **unchanged since scanning** — same size, file count and last-write time, with no newly appeared protected content or reparse point

Configured roots themselves are never candidates; only folders discovered beneath them can be acted on.

## Deletion modes

- **Recycle Bin** — the default for every confirmed build-artifact match. Items can be restored from the Windows Recycle Bin
- **Move to Archive** — moves the whole folder into a configured archive directory. Collisions are **skipped, never overwritten**, and the destination must not sit inside the source
- **Delete permanently** — available only when **Allow permanent deletion for this profile (opt-in)** is enabled in the profile editor, and only with a separate acknowledgment checkbox in the confirmation window. If the acknowledgment is missing, the item is skipped

There are **no forced unlocks** and no automatic fallback from Recycle Bin to permanent deletion. A file locked by another process fails with its own reported outcome; the remaining items continue.

## Archive rules

- The archive directory comes from the profile, or from the Settings default when the profile sets none. When neither is set, **Move to Archive** items fail as not configured
- It must be an absolute path, must not be a filesystem root, and must not be a scanned root or a parent of one
- It may sit inside a scanned root **only if it is excluded**; otherwise the location is refused and archive items are skipped with `Archive directory refused: …`
- It is **auto-excluded** — archive content is never scanned or cleaned again
- The destination keeps the **root folder name and relative path** — `…\Archive\<root name>\<relative path>`
- An existing destination is a **collision**: the item is skipped and the existing archive content is left untouched
- Cross-volume moves are staged as copy then delete with best-effort rollback, so no half-moved item is left in the archive
- A same-volume archive **reorganises files but does not free disk space**; the confirmation window states this when it applies

## Local and offline

Everything DevCleaner stores stays on the machine: profiles, templates, rules, sessions, history and logs under `%LOCALAPPDATA%\DevCleaner\` (or the `--data-dir` path). There is no account, no cloud connection and no telemetry. The only network activity is the optional [update check](auto-update.md).

## AI is advisory only

DevCleaner contains no AI acting on your files. Any future optional AI assistance is specified as advisory only — off by default, clearly labelled, and never able to delete, archive or move anything. See [Possible Future Features](roadmap.md).
