[CmdletBinding()]
param(
    [switch]$AllowNewerSdk
)

$ErrorActionPreference = 'Stop'
$expectedSdk = '11.0.100-preview.7.26381.103'
$minimumBuild = 28000
$minimumWindowsSdk = [version]'10.0.28000.0'

function Write-Check([string]$Name, [bool]$Ok, [string]$Detail) {
    $prefix = if ($Ok) { '[OK] ' } else { '[FAIL] ' }
    Write-Host ($prefix + $Name + ' - ' + $Detail) -ForegroundColor $(if ($Ok) { 'Green' } else { 'Red' })
    if (-not $Ok) { $script:failed = $true }
}

$failed = $false
$isWindowsHost = $IsWindows -or $env:OS -eq 'Windows_NT'
Write-Check 'Windows host' $isWindowsHost ($PSVersionTable.OS ?? [System.Environment]::OSVersion.VersionString)
if (-not $isWindowsHost) {
    throw 'The full WinKero build requires Windows 11. Core source can still be inspected on other hosts.'
}

$is64 = [Environment]::Is64BitOperatingSystem
Write-Check 'x64 OS' $is64 ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString())

$os = [System.Environment]::OSVersion.Version
Write-Check 'Windows Insider build' ($os.Build -ge $minimumBuild) ("build {0}; required >= {1}" -f $os.Build, $minimumBuild)

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
Write-Check '.NET CLI' ($null -ne $dotnet) ($dotnet.Source ?? 'not found')
if ($dotnet) {
    $installedSdks = @(& dotnet --list-sdks) | ForEach-Object {
        if ($_ -match '^([^\s]+)\s+\[') {
            $Matches[1]
        }
    }

    if ($AllowNewerSdk) {
        $sdk = $installedSdks |
            Where-Object {
                [version]($_ -replace '-.*$', '') -ge [version]'11.0.100'
            } |
            Select-Object -Last 1
    }
    else {
        $sdk = $installedSdks |
            Where-Object { $_ -eq $expectedSdk } |
            Select-Object -First 1
    }

    $sdkOk = [bool]$sdk

    $detail = if ($sdkOk) {
        "found $sdk; expected $expectedSdk"
    }
    elseif ($installedSdks.Count -gt 0) {
        "installed: $($installedSdks -join ', '); expected $expectedSdk"
    }
    else {
        "no SDKs installed; expected $expectedSdk"
    }

    Write-Check '.NET SDK pin' $sdkOk $detail
}
$git = Get-Command git -ErrorAction SilentlyContinue
Write-Check 'Git' ($null -ne $git) ($git.Source ?? 'not found')

$pwsh = Get-Command pwsh -ErrorAction SilentlyContinue
Write-Host ("[INFO] PowerShell 7: {0}" -f ($pwsh.Source ?? 'not installed; optional shell profile omitted'))

$gitBashCandidates = @(
    "$env:ProgramFiles\Git\bin\bash.exe",
    "${env:ProgramFiles(x86)}\Git\bin\bash.exe",
    "$env:LOCALAPPDATA\Programs\Git\bin\bash.exe"
) | Where-Object { $_ -and (Test-Path $_) }
Write-Host ("[INFO] Git Bash: {0}" -f (($gitBashCandidates | Select-Object -First 1) ?? 'not installed; optional shell profile omitted'))

$wsl = Get-Command wsl.exe -ErrorAction SilentlyContinue
Write-Host ("[INFO] WSL: {0}" -f ($wsl.Source ?? 'not installed; optional WSL profiles omitted'))

$kitsRoot = Get-ItemPropertyValue 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -Name KitsRoot10 -ErrorAction SilentlyContinue
$sdkVersions = @()
if ($kitsRoot) {
    $includeRoot = Join-Path $kitsRoot 'Include'
    if (Test-Path $includeRoot) {
        $sdkVersions = Get-ChildItem $includeRoot -Directory | ForEach-Object {
            $v = $null
            if ([version]::TryParse($_.Name, [ref]$v)) { $v }
        } | Sort-Object -Descending
    }
}
$bestSdk = $sdkVersions | Select-Object -First 1
Write-Check 'Windows SDK' ($bestSdk -and $bestSdk -ge $minimumWindowsSdk) ("found {0}; required >= {1}" -f ($bestSdk ?? 'none'), $minimumWindowsSdk)

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path $vswhere) {
    $vs = & $vswhere -latest -prerelease -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -format json | ConvertFrom-Json
    Write-Check 'Visual Studio Insiders/C++ workload' ($null -ne $vs) ($vs.displayName ?? 'not found')
} else {
    Write-Check 'Visual Studio discovery' $false 'vswhere.exe not found'
}

if ($failed) { throw 'WinKero environment verification failed.' }
Write-Host 'WinKero environment verification passed.' -ForegroundColor Green
