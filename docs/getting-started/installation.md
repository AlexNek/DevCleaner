# Installation

## Download

Download the latest release from [GitHub Releases](https://github.com/AlexNek/DevCleaner/releases):

- **`DevCleaner-Setup-x.y.z.exe`** — setup wizard with Start Menu shortcut and optional desktop shortcut (recommended)
- **`DevCleaner-x.y.z.msi`** — standalone MSI for enterprise deployment
- **`DevCleaner-Setup-x.y.z.exe.sha256`** — SHA-256 checksum published beside the setup executable

## Install

Run the setup wizard and follow the prompts. The wizard shows the license agreement before installing. Admin rights are required — DevCleaner installs for all users to `C:\Program Files\DevCleaner` and appears in **Settings → Apps** with its own icon.

!!! warning "Windows SmartScreen Warning"
    On first run you may see a **"Windows protected your PC"** dialog from Microsoft Defender SmartScreen. This happens because the installer is not code-signed with a purchased certificate — it does **not** mean the software is unsafe.

    To proceed:

    1. Click **"More info"**
    2. Click **"Run anyway"**

    This is standard behavior for open-source applications distributed outside the Microsoft Store. You can verify the file integrity using the published SHA-256 checksum.

!!! info "No .NET runtime needed"
    DevCleaner ships self-contained. You don't need to install .NET separately.

The installed setup also supports maintenance actions — update, repair and uninstall — from **Settings → Apps → DevCleaner → Modify**.

## Silent Install

The installer is a WiX Burn bootstrapper. For deployment scripts or automation:

```batch
DevCleaner-Setup-x.y.z.exe /quiet      :: fully silent, no UI
DevCleaner-Setup-x.y.z.exe /passive    :: progress UI only, no interaction
```

The in-app updater launches the setup with these switches:

```batch
DevCleaner-Setup-x.y.z.exe /passive /norestart /relaunch
```

`/relaunch` starts DevCleaner again after the update completes.

To install the MSI directly without the wizard:

```batch
msiexec /i DevCleaner-x.y.z.msi /qn
```

## Auto-Update

DevCleaner checks for updates automatically three seconds after startup. When a new version is available, a non-blocking banner appears at the top of the main window. See [Auto-Update](../auto-update.md) for the full flow.

You can also check manually: click **About** in the toolbar, then **Check for updates** in the About dialog.

## Uninstall

Use Windows **Settings → Apps → DevCleaner → Uninstall**, or the maintenance action in the wizard.

Your settings, profiles, sessions, history and logs live in `%LOCALAPPDATA%\DevCleaner\` and are not removed on uninstall.
