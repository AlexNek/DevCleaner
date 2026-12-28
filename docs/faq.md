# FAQ

## General

### What exactly does DevCleaner delete?

Only folders you explicitly mark and confirm in a cleanup run. It reports build artifacts, caches, dependency stores and documentation output matched by its templates and your custom rules — then acts only on the findings you decide on and confirm, after revalidating each item. It never touches source files, project files or version-control metadata; those block a candidate as a whole.

### Does it work on Windows only?

Yes. DevCleaner is a WPF desktop application for Windows 10 and Windows 11.

### Do I need .NET installed?

No. The installer includes everything DevCleaner needs.

### Why does Windows warn that the publisher is unknown?

The installers are not code-signed with a purchased certificate, so Microsoft Defender SmartScreen may show **"Windows protected your PC"** with **Publisher: Unknown publisher** on first run of the setup wizard or the MSI. Click **Run anyway** to continue — this does not mean the software is unsafe. See [Installation](getting-started/installation.md#install) for the dialog and the SHA-256 checksum.

### Does DevCleaner send any data anywhere?

No account, no cloud, no telemetry, no database. Everything is stored locally under `%LOCALAPPDATA%\DevCleaner\` (or the `--data-dir` you pass). The only network activity is the optional [update check](auto-update.md).

## Decisions and templates

### Why is `.venv` suggested Keep while `node_modules` is suggested Recycle Bin?

A Python virtual environment may contain packages that are no longer downloadable, or that were installed from local or private sources; recreating it can be costly or impossible. `node_modules` is restored from the lockfile by the package manager. Legacy NuGet `packages` folders are suggested **Keep** for the same reason — the folder holds exact restored versions of old, unlisted or privately hosted packages.

### Why is my `.vs` folder not reported?

`.vs` holds local Visual Studio options that are not regenerated, so DevCleaner never reports it as a cleanup finding.

### Why is a folder with a familiar name not reported?

Because the confirming project markers are missing — a folder named `bin`, `target` or `dist` without its project file is not assumed to be build output. Generic names (`dist`, `out`, `build`, `artifacts`) additionally need build-output evidence. See [Troubleshooting](troubleshooting.md#no-findings-or-a-folder-i-expected-is-missing).

### What do STALE and ELIGIBLE mean?

- **STALE** — the folder's last write is older than the age threshold (default **1095 days**). Stale non-build folders are suggested for **Move to Archive** rather than Recycle Bin
- **ELIGIBLE** — confirmed, fully measured, not blocked, still discovered, and suggested for **Recycle Bin** or **Move to Archive**. Only eligible findings are touched by **Mark all eligible**

### Why did changing a setting not change the findings?

The protection level, age threshold and discovery settings are applied during scanning. Rescan after changing any of them.

### How do I make DevCleaner find my project's build folder?

Add a [custom rule](templates-and-rules/custom-rules.md) for its name or relative-path pattern and enable it in the profile. Custom rules are recommended over widening generic built-in names.

## Cleanup

### Can I undo a cleanup?

- **Recycle Bin** — restore from the Windows Recycle Bin
- **Move to Archive** — the archive keeps the root folder name and relative path; History records the source and the archive destination for every moved item
- **Delete permanently** — this cannot be undone; it is opt-in per profile and requires a separate acknowledgment

### Why didn't I get disk space back?

Recycle Bin items keep their space until the Recycle Bin is emptied. Moving to an archive on the **same volume** only reorganises files; the confirmation window tells you when that applies. An archive on a different volume frees space on the source volume.

### What happens if I close DevCleaner during cleanup?

The current item finishes and the run is recorded in History with the remaining items as **Cancelled**. Reopen DevCleaner and use **Resume cleanup (N)…** to continue with the remaining marked items. Permanent deletion requires the acknowledgment again; the other decisions are not re-confirmed.

### Why was an item skipped or failed?

Items are skipped when they changed since scanning, became excluded, contain newly appeared protected content or reparse points, or collide with an existing archive destination. Failures are usually locked files or access denied. The reason is recorded in **History → Notes**. See [Troubleshooting](troubleshooting.md#cleanup-skipped-or-failed-items).

### Can I scan several places at once?

Yes — create a [profile](profiles-and-roots.md) per set of roots. Nested roots collapse into the broader root.

## Data and history

### Where is my data stored?

Under `%LOCALAPPDATA%\DevCleaner\` — settings, profiles, templates, rules, sessions, history and logs as plain JSON files. Pass `--data-dir <path>` to keep everything in another folder.

### How long is history kept?

The last **200 runs** by default; change it in **Settings… → General → History retention (runs)**. Logs are kept for 14 days.

### Can I export a report?

Yes — select a run in **History** and use **Export HTML…** or **Export CSV…**.

## Licensing

### How is DevCleaner licensed?

The compiled binaries are released under the MIT License. The source code is licensed under the PolyForm Shield License 1.0.0 with an Open Source Exception; commercial licensing is available separately. Copyright © 2026 Alex Nek. See the [LICENSE](https://github.com/AlexNek/DevCleaner/blob/main/LICENSE) file for the full terms.
