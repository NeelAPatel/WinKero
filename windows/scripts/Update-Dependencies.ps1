[CmdletBinding()]
param([switch]$Apply)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    Write-Host 'Current WinKero pins:' -ForegroundColor Cyan
    Select-String -Path Directory.Packages.props -Pattern 'PackageVersion' | ForEach-Object { $_.Line.Trim() }
    Write-Host ''
    Write-Host 'Audit these first-party/current sources before changing pins:' -ForegroundColor Cyan
    @(
        'https://github.com/microsoft/WindowsAppSDK/releases',
        'https://dotnet.microsoft.com/en-us/download/dotnet/11.0',
        'https://www.nuget.org/packages/Microsoft.Windows.SDK.BuildTools',
        'https://github.com/microsoft/terminal/releases',
        'https://www.nuget.org/packages/Microsoft.Windows.Console.ConPTY',
        'https://www.nuget.org/packages/EasyWindowsTerminalControl.WinUI'
    ) | ForEach-Object { Write-Host " - $_" }
    if (-not $Apply) {
        Write-Host '\nReport-only mode. Re-run with -Apply after manually updating approved exact versions.' -ForegroundColor Yellow
        exit 0
    }
    Get-ChildItem -Path . -Filter packages.lock.json -Recurse -File -ErrorAction SilentlyContinue | Remove-Item -Force
    dotnet restore WinKero.slnx --force-evaluate
    Write-Host 'Lock files regenerated. Review dependency and license diffs before committing.' -ForegroundColor Yellow
} finally { Pop-Location }
