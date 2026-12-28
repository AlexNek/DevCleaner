# verify-installer-payload.ps1 — refuse a package that would install an incomplete application
#
# One question, two checks:
#   -PublishDir <path>  the publish folder the MSI harvests
#   -MsiPath <path>     a built MSI, read through the Windows Installer COM API
#
# The published application is refused when its entry executable (`DevCleaner.exe`) or its
# configuration file (`appsettings.json`) is absent: an installed copy without either starts
# broken or cannot read its settings. The same two files are required in the package's tables:
# an MSI whose harvest misses them installs a product that never runs. Offline and local,
# non-zero exit on failure — CI reaches it through build-installer-wix.ps1, which
# .github/actions/build-installer already runs.
#
# Usage:
#   .\verify-installer-payload.ps1 -PublishDir ..\..\src\DevCleaner.UI\bin\publish
#   .\verify-installer-payload.ps1 -MsiPath ..\..\artifacts\DevCleaner-1.5.1.msi
#   .\verify-installer-payload.ps1 -PublishDir <folder> -MsiPath <file>

param(
    [string]$PublishDir = "",
    [string]$MsiPath = ""
)

$ErrorActionPreference = "Stop"

# The COM reading of a package's tables lives in one place for every script that reads them:
# Read-MsiRows, Get-LongName and Get-InstalledPath are shared, not copied.
. "$PSScriptRoot\MsiTables.ps1"

# The files without which the published application cannot start or read its settings.
$script:RequiredFiles = @("DevCleaner.exe", "appsettings.json")

function Write-Pass([string]$message) {
    Write-Host "OK      $message" -ForegroundColor Green
}

function Write-Fail([string]$message) {
    Write-Host "FAILED  $message" -ForegroundColor Red
}

function Test-PublishPayload([string]$Path) {
    $full = Get-InputPath $Path

    if (-not (Test-Path -LiteralPath $full -PathType Container)) {
        Write-Fail "publish folder '$full' does not exist"
        return $false
    }

    $missing = @($script:RequiredFiles | Where-Object {
            -not (Test-Path -LiteralPath (Join-Path $full $_) -PathType Leaf)
        })

    if ($missing.Count -gt 0) {
        Write-Fail "publish folder '$full' lacks $($missing -join ', '), so an installed copy would not start with its settings"
        return $false
    }

    Write-Pass "publish folder '$full' carries $($script:RequiredFiles -join ', ')"
    return $true
}

function Test-MsiPayload([string]$Path) {
    $full = Get-InputPath $Path

    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) {
        Write-Fail "MSI '$full' does not exist"
        return $false
    }

    $installer = New-Object -ComObject WindowsInstaller.Installer
    $database = $null

    try {
        $database = $installer.OpenDatabase($full, 0)

        # A directory's readable name is never its `Directory` key: the WiX harvest generates a key
        # (e.g. `d7C_YGZt0EL9maH0_RkdLV4dpUyU`) and keeps the name in `DefaultDir`, so the location of
        # a file is walked through `Directory_Parent` reading `DefaultDir` at every step.
        $directories = @{}
        foreach ($row in @(Read-MsiRows $database "SELECT Directory, Directory_Parent, DefaultDir FROM Directory")) {
            $directories[$row[0]] = @{ Parent = $row[1]; Name = (Get-LongName $row[2] -Directory) }
        }

        $components = @{}
        foreach ($row in @(Read-MsiRows $database "SELECT Component, Directory_ FROM Component")) {
            $components[$row[0]] = $row[1]
        }

        $files = @(Read-MsiRows $database "SELECT File, Component_, FileName FROM File")

        $paths = @{}
        foreach ($key in $directories.Keys) {
            $paths[$key] = Get-InstalledPath $key $directories
        }

        # File names per installed directory: the two required files must sit in the install
        # folder itself, not merely somewhere below it.
        $namesByDirectory = @{}
        foreach ($file in $files) {
            $directoryKey = $components[$file[1]]
            if (-not $directoryKey) { continue }

            $path = $paths[$directoryKey]
            if (-not $path) { continue }

            if (-not $namesByDirectory.ContainsKey($path)) {
                $namesByDirectory[$path] = New-Object System.Collections.ArrayList
            }
            [void]$namesByDirectory[$path].Add((Get-LongName $file[2]))
        }

        $complete = @()
        foreach ($path in $namesByDirectory.Keys) {
            $names = $namesByDirectory[$path]
            $found = @($script:RequiredFiles | Where-Object {
                    $required = $_
                    @($names | Where-Object { $_ -ieq $required }).Count -gt 0
                })
            if ($found.Count -eq $script:RequiredFiles.Count) {
                $complete += "$path ($($found -join ', '))"
            }
        }

        if ($complete.Count -eq 0) {
            Write-Fail "MSI '$full' installs $($files.Count) file(s) and none of them as the complete set '$($script:RequiredFiles -join ', ')' in one directory, so the installed product would not start with its settings"
            return $false
        }

        Write-Pass "MSI '$full' installs $($files.Count) file(s), among them $($complete[0])"
        return $true
    }
    finally {
        if ($null -ne $database) { [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($database) }
        [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($installer)
    }
}

if (-not $PublishDir -and -not $MsiPath) {
    Write-Host "Usage: verify-installer-payload.ps1 -PublishDir <folder> and/or -MsiPath <file>" -ForegroundColor Yellow
    exit 1
}

$checks = 0
$failed = $false

if ($PublishDir) {
    $checks++
    if (-not (Test-PublishPayload $PublishDir)) { $failed = $true }
}

if ($MsiPath) {
    $checks++
    if (-not (Test-MsiPayload $MsiPath)) { $failed = $true }
}

if ($failed) {
    Write-Host "The package is missing required application files (see the FAILED line above)." -ForegroundColor Red
    exit 1
}

Write-Host "Payload verified: $checks check(s) passed." -ForegroundColor Green
exit 0
