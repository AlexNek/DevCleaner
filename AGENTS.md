# DevCleaner — Architecture & Agent Rules

Codifies the engineering rules DevCleaner follows, aligned with the reference
projects **`DbClone_private`** (`AGENTS.md` "Architecture Rules") and
**`WhereIsIt.NET_private`**. Those reference folders are **READ-ONLY** — never
modify them.

Feature and design detail lives in [`features/developer-cleaner-idea.md`](features/developer-cleaner-idea.md)
and [`features/discovery-cleanup-mode.md`](features/discovery-cleanup-mode.md);
this file states the engineering rules, not the product scope.

## Target framework & stack (.NET 11)

- **TargetFramework:** `net11.0-windows10.0.19041.0` (WPF — the Windows 10 SDK platform is required by SkiaSharp 3 / LiveCharts2 charts), `OutputType=WinExe`, `UseWPF=true`.
- **SDK:** pinned in `global.json` → `11.0.100`, `rollForward: latestFeature`.
- **MVVM:** CommunityToolkit.Mvvm (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`) — never hand-roll a `RelayCommand`/`ViewModelBase`.
- **DI / composition:** Microsoft.Extensions.Hosting / DependencyInjection. `App.xaml.cs` is the composition root.
- **Configuration:** Microsoft.Extensions.Configuration (JSON files).
- **Logging:** Serilog + `Serilog.Sinks.File` (+ `Serilog.Extensions.Hosting`).
- **UI:** WPF-UI (Fluent); Fluent.Ribbon where a ribbon fits; LiveCharts2 (`LiveChartsCore.SkiaSharpView.WPF`) for charts.
- **Nullable + ImplicitUsings:** `enable`, set centrally in `Directory.Build.props`.
- Package versions align with `WhereIsIt.NET_private` (e.g. CommunityToolkit.Mvvm 8.4.2, WPF-UI 4.3.0, Serilog 4.4.0).

## Layering (strict one-way)

Dependencies point one way only — the UI never reaches the filesystem, and the
domain never names the UI:

```
DevCleaner.UI (WPF) → DevCleaner.Application → DevCleaner.Domain
                                   DevCleaner.Infrastructure → Domain
        (filesystem, recycle bin, archive — behind Domain/Application interfaces)
```

- **Domain** — the cleanup model, rules, findings, and safety invariants. Names no UI, no filesystem.
- **Application** — workflows/handlers and services (scan, investigate, decide, cleanup, archive). References Domain only; no provider/infra specifics.
- **Infrastructure** — implements filesystem / recycle-bin / archive access behind interfaces.
- **UI (WPF)** — talks to Application services via injected interfaces; never touches `System.IO` directly.

Concrete project names and folder layout are finalized at design time; the
layering direction above is fixed.

## SOLID & clean code (MANDATORY)

- Each class has ONE responsibility and ONE reason to change. No monolithic classes.
- **Thin ViewModels** (≤200 lines, 300 max) that *orchestrate* → **Handler classes**
  (one per workflow: scan, investigate, decide, cleanup, archive) → **Services**
  (injected interfaces). Methods ≤30 lines (50 max).
- New workflows are added by new classes, not by editing existing ViewModels (OCP).
- ViewModels depend on abstractions, never concrete infrastructure types (DIP).
- ❌ No `System.IO.File` / `System.IO.Directory` calls in ViewModels — go through an abstraction.
- Settings are plain DTOs; all file I/O for settings lives in a service behind an interface.

## Domain safety invariants (DevCleaner-specific — non-negotiable)

From the feature specs; an agent must never violate these:

- **Discover broadly; delete only explicitly selected and confirmed targets.** Starting a scan never authorizes deletion.
- Scanning, investigating, and cleanup are **separate operations**; investigation never changes files, and the window's only action, **Exclude (false positive)**, records a profile decision; deletions and archive moves happen only in cleanup mode from the main window's confirmed, revalidated workflow.
- **Preview first.** Every action is traceable to a selected candidate and a matching rule.
- **Recycle Bin is the default**; permanent deletion is opt-in with a separate confirmation.
- **Never touch protected content** (`.git`, `.hg`, `.svn`, project/solution/source files); enforce **root protection** and **containment revalidation** before any delete or move.
- Skip reparse points / junctions / symlinks; **no forced unlocks**; report per-item failures.
- **Archive moves** go only to a user-configured, auto-excluded destination; collisions are skipped, never overwritten.
- **AI is advisory only** — it never deletes, archives, or moves autonomously.

## Repository & build conventions

- Shared `Directory.Build.props` (TFM, Nullable, ImplicitUsings, LangVersion, GenerateDocumentationFile). Follow `WhereIsIt.NET_private`'s stricter `TreatWarningsAsErrors=true`.
- `global.json` pins the SDK (11.0.100).
- `.editorconfig`, `.gitattributes`, `.gitignore`.
- Solution file: `.slnx`.
- `CHANGELOG.md` in [Keep a Changelog](https://keepachangelog.com/) format (`## [Unreleased]`; categories Added / Changed / Deprecated / Removed / Fixed / Security); GitVersion.MsBuild for semantic versioning; GitHub Actions CI/CD.
- Workflow folders at repo root: `bugs/`, `features/`, `refactors/`, `reviews/`, `docs/` (DevCleaner already uses these). Use `scratch/` for spikes.

## Testing

- xUnit + FluentAssertions (+ NSubstitute for mocks), matching the reference projects; a `*.Test` project per layer.
- **Hermetic** — unit/integration tests never touch real user roots or live data; use temp directories and obviously fake paths.
- ❌ Never put real hostnames, usernames, passwords, or actual user folder paths in tests or documentation.

## Edit discipline (MANDATORY)

- Make surgical edits only: change exactly what the task requires.
- Never refactor, "simplify", or restructure adjacent working code unless explicitly asked.
- If a change seems to require touching unrelated structure, stop and ask first.

## Plan implementation authorization (MANDATORY)

- ❌ NEVER implement a plan (production code, tests, workflow edits) without a clear, explicit task authorizing that implementation.
- ✅ A request to review, validate, audit, verify, or "correct the findings" of a plan authorizes the review-record work only — never implementation.
- ✅ Even a PASS verdict does not authorize coding; implementation begins only on a direct "implement this / execute phase N" instruction.

## Reference projects (READ-ONLY)

- `DbClone_private` and `WhereIsIt.NET_private` are the style/architecture references.
- **Read them; never create, edit, move, or delete anything inside them.**