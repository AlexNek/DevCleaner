# Possible Future Features

This page collects ideas for potential future enhancements — **nothing here is scheduled**. Every feature is implemented only when a user actually needs it. The list exists so that when a requirement comes up, the design space is already visible.

!!! note "User-driven development"
    DevCleaner evolves based on user requirements, not a predefined roadmap. If you need a feature from this page, open an issue or request it — that's what moves it from "possible" to "implemented".

## Priority Legend

| Tag | Meaning |
|-----|---------|
| 💡 **Backlog** | Useful idea — will be implemented when a user needs it |
| 🔬 **Exploratory** | Open question — feasibility or design not yet settled |

---

## Additional Findings

| Feature | Priority | Description |
|---------|----------|-------------|
| **File-level findings** | 💡 Backlog | Report individual leftover files inside projects, not only folders — for example `Thumbs.db`, `*.tmp`, Office lock files (`~$*`), crash dumps (`*.dmp`) and editor backups (`*.dia~`). An optional minimum age would keep recent files out of the results, and uncertain patterns such as `*.bak` would be flagged with a warning rather than suggested for cleanup. |

---

## Cleanup & Recovery

| Feature | Priority | Description |
|---------|----------|-------------|
| **Move back from archive** | 🔬 Exploratory | An undo action that moves archived items back to their original location. History already records the source and archive destination of every moved item, so the information is there — the open question is how to keep a move-back as safe as archiving itself. |

---

## Scoping & Profiles

| Feature | Priority | Description |
|---------|----------|-------------|
| **Scoping suggestions for broad roots** | 🔬 Exploratory | When a root matches only a small fraction of the scanned tree (for example a drive root or the user profile folder), offer the project-dense subfolders as narrower roots. Today overly broad roots only produce a warning above the findings. |

---

## Optional AI Assistance

| Feature | Priority | Description |
|---------|----------|-------------|
| **Advisory AI support** | 🔬 Exploratory | Optional, off by default, and advisory only: decision suggestions for unconfirmed findings, summarising results, natural-language filtering, rule and scoping proposals, and duplicate flagging. A local model is preferred; all output would be clearly labelled, AI would never bypass the safety rules, and it would never delete, archive or move anything autonomously. |

---

## Already Implemented

For reference, these areas are **already shipped** in the current release:

- Discovery-first scanning with project-marker confirmation and a saved session per profile
- 49 built-in templates across languages, web frameworks, documentation sites, mobile and infrastructure tools
- Custom rules with relative-path patterns and marker requirements
- Per-profile roots, exclusions, archive override, age threshold, permanent-deletion opt-in and protection levels (Balanced / Paranoid)
- Protected-content screening that blocks a candidate as a whole, reparse-point skipping and per-item revalidation
- Five explicit decisions — Keep, Exclude, Move to Archive, Recycle Bin, Delete permanently
- Recycle Bin by default, archive with collision safety, opt-in permanent deletion with separate acknowledgment
- Findings overview with folder tree, charts, filters, search and warning categories
- Read-only investigation window with largest-files view and **Exclude (false positive)**
- Pause, cancel and resume of cleanup runs
- Local history with HTML and CSV export, retention settings and logs
- In-app auto-update with verified downloads
