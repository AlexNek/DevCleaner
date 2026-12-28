# Auto-Update

DevCleaner checks a release feed for new versions and can install an update for you. Updating is always your choice — nothing is downloaded until you click **Update**.

## Startup check

About **3 seconds after startup**, DevCleaner checks the update feed silently. A failed or offline check never interrupts your work. When a newer version is found, a non-blocking **Update available** banner appears above the main content.

## The update banner

| Action | What it does |
|--------|--------------|
| **What's new** | Opens the release page in your browser |
| **Update** | Downloads the installer, verifies it, launches it and closes DevCleaner |
| **Retry** | Appears after a failed download or install |
| **Dismiss** | Hides the error message; the banner stays available for another attempt |

While an update downloads, the banner shows a progress ring and a percentage. When the installer starts it shows **Installing…**.

## Checking from the About dialog

**About** (in the main toolbar) shows the app version, documentation and repository links and the last update check result:

- **You're up to date.** — the **Check for updates** button is shown
- **A new version (X.Y.Z) is available.** — the **Update now** button is shown
- **Could not check for updates: …** — the reason is shown and **Check for updates** remains available

Clicking **Check for updates** reports errors, unlike the silent startup check.

![About DevCleaner dialog with numbered callouts](images/about.png)

1. **Name and version** — the product name and the version this build reports.
2. **What DevCleaner does** — the one-line safety promise.
3. **Documentation and repository links** — open the user manual or the GitHub repository.
4. **Update check status** — the result of the last check, or why it could not run (here: no update feed URL is configured yet, because the first release is not published).
5. **Check for updates** — runs the update check again and reports errors.
6. **Close** — dismisses the dialog.

## How an update is installed

1. DevCleaner picks the installer asset that matches your architecture — `DevCleaner-Setup-<version>.exe`, or the platform-suffixed variant for other architectures
2. The installer is downloaded to a temporary folder under your user profile, with a progress percentage
3. The download is **verified** against the SHA-256 checksum published in the release, or a sibling `.sha256` file. A missing checksum or a mismatch aborts the update — the installer is never run unverified
4. The installer runs with `/passive /norestart /relaunch`, and DevCleaner closes so its files can be replaced
5. The installer restarts DevCleaner when it finishes — the relaunch step is logged to `%TEMP%\devcleaner-relaunch.log`

## When an update fails

Failures are described in plain language in the banner:

- **Not enough disk space** — free some space and click **Retry**
- **Permission denied** — the update folder or installer could not be used; check permissions or allow the installer to run
- **Antivirus blocked the installer** — allow the installer or add an exception, then retry
- **Download failed** — check your internet connection
- **Checksum problems** — the release metadata was missing or did not match; the installer is discarded

Stale download folders from earlier attempts are cleaned up automatically.

## Update feed configuration

The feed URL lives in `appsettings.json` beside the executable as `Update:Url`. It can be overridden per machine with the `Update__Url` environment variable. When the URL is empty, the check is skipped and the About dialog reports **No update feed URL is configured.** — this is expected before a release feed is published.
