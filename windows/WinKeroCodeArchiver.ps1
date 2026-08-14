param(
    [string]$Source
)

$ErrorActionPreference = "Stop"

# ------------------------------------------------------------
# Resolve source root
# ------------------------------------------------------------

if ($Source) {
    $sourceRoot = (Resolve-Path $Source).Path
}
elseif (Test-Path (Join-Path $PSScriptRoot "WinKero.slnx")) {
    # Script is sitting directly beside WinKero.slnx
    $sourceRoot = $PSScriptRoot
}
elseif (Test-Path (Join-Path $PSScriptRoot "solution\WinKero.slnx")) {
    # Layout: windows\solution\WinKero.slnx
    $sourceRoot = Join-Path $PSScriptRoot "solution"
}
elseif (Test-Path (Join-Path (Get-Location) "WinKero.slnx")) {
    # Current working directory is the solution root
    $sourceRoot = (Get-Location).Path
}
else {
    throw @"
Could not locate WinKero.slnx.

Run this script from the WinKero Windows folder,
or provide the source explicitly:

    .\Export-WinKeroArchive.ps1 -Source "F:\path\to\solution"
"@
}

# ------------------------------------------------------------
# Archive paths
# ------------------------------------------------------------

$timestamp   = Get-Date -Format "yyyy-MM-dd_HH-mm-ss"
$archiveName = "WinKero archival $timestamp"

$archiveDir = Join-Path $PSScriptRoot "_archives"
$zipPath    = Join-Path $archiveDir "$archiveName.zip"

# Use TEMP so the staging copy cannot recursively copy itself.
$stageRoot = Join-Path $env:TEMP "$archiveName-$([guid]::NewGuid().ToString('N'))"

New-Item -ItemType Directory -Path $archiveDir -Force | Out-Null
New-Item -ItemType Directory -Path $stageRoot -Force | Out-Null

Write-Host ""
Write-Host "WinKero source archive" -ForegroundColor Cyan
Write-Host "Source : $sourceRoot"
Write-Host "Output : $zipPath"
Write-Host ""

try {
    # ------------------------------------------------------------
    # Copy source-only tree
    # ------------------------------------------------------------

    $robocopyArgs = @(
        $sourceRoot
        $stageRoot
        "/E"

        # Generated / rebuildable directories
        "/XD"
        ".git"
        ".vs"
        "bin"
        "obj"
        "TestResults"
        "node_modules"
        "packages"
        "artifacts"
        "_archives"
        "WinKero-v*-source"

        # Generated / diagnostic files
        "/XF"
        "*.user"
        "*.suo"
        "*.binlog"
        "*.trx"
        "*.dmp"
        "*.hdmp"
        "*.tmp"
        "*.bak"
        "*.log"

        # Don't spend forever retrying locked garbage.
        "/R:2"
        "/W:1"

        # Less noisy output.
        "/NFL"
        "/NDL"
        "/NP"
    )

    & robocopy @robocopyArgs

    $robocopyExit = $LASTEXITCODE

    # Robocopy 0-7 = success / success with differences.
    # 8+ = actual failure.
    if ($robocopyExit -ge 8) {
        throw "Robocopy failed with exit code $robocopyExit."
    }

    # ------------------------------------------------------------
    # Sanity checks
    # ------------------------------------------------------------

    if (-not (Test-Path (Join-Path $stageRoot "WinKero.slnx"))) {
        throw "Archive staging copy does not contain WinKero.slnx."
    }

    $junk = Get-ChildItem $stageRoot -Directory -Recurse -Force |
        Where-Object {
            $_.Name -in @(
                ".vs",
                "bin",
                "obj",
                "TestResults",
                "node_modules"
            )
        }

    if ($junk) {
        Write-Warning "Unexpected generated directories remain in staging:"
        $junk.FullName | ForEach-Object {
            Write-Warning "  $_"
        }
    }

    # ------------------------------------------------------------
    # ZIP
    # ------------------------------------------------------------

    & tar.exe -a -c -f $zipPath -C $stageRoot .

    if ($LASTEXITCODE -ne 0) {
        throw "tar.exe failed with exit code $LASTEXITCODE."
    }

    if (-not (Test-Path $zipPath)) {
        throw "Archive was not created."
    }

    $zip = Get-Item $zipPath

    Write-Host ""
    Write-Host "Archive complete." -ForegroundColor Green
    Write-Host ""
    Write-Host "File : $($zip.Name)"
    Write-Host "Size : $([math]::Round($zip.Length / 1MB, 2)) MB"
    Write-Host "Path : $($zip.FullName)"
}
finally {
    # TEMP staging copy is always disposable.
    Remove-Item $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
}