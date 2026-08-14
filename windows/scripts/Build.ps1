[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')][string]$Configuration = 'Debug',
    [switch]$Publish,
    [switch]$SkipEnvironmentCheck
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipEnvironmentCheck) { & "$PSScriptRoot/Verify-Environment.ps1" }
    $locks = Get-ChildItem -Path . -Filter packages.lock.json -Recurse -File -ErrorAction SilentlyContinue
    if ($locks.Count -gt 0) {
        dotnet restore WinKero.slnx --locked-mode
    } else {
        Write-Warning 'No packages.lock.json files exist yet; generating them with the first restore. Review and commit them before release.'
        dotnet restore WinKero.slnx
    }
    dotnet build WinKero.slnx -c $Configuration --no-restore -p:Platform=x64
    if ($Publish) {
        $out = Join-Path $root 'artifacts/publish/win-x64'
        if (Test-Path $out) { Remove-Item -Recurse -Force $out }
        New-Item -ItemType Directory -Force -Path $out | Out-Null

        dotnet publish src/WinKero.App/WinKero.App.csproj -c Release -r win-x64 --self-contained true --no-restore -o $out

        $processOut = Join-Path $out 'helpers/process'
        $elevatedOut = Join-Path $out 'helpers/elevated'
        New-Item -ItemType Directory -Force -Path $processOut,$elevatedOut | Out-Null
        dotnet publish src/WinKero.ProcessHost/WinKero.ProcessHost.csproj -c Release -r win-x64 --self-contained true --no-restore -o $processOut
        dotnet publish src/WinKero.ElevatedHost/WinKero.ElevatedHost.csproj -c Release -r win-x64 --self-contained true --no-restore -o $elevatedOut

        dotnet run --project tests/WinKero.SmokeTests/WinKero.SmokeTests.csproj -c Release -- --published $out
        Write-Host "Published WinKero v0.1 to $out" -ForegroundColor Green
    }
} finally { Pop-Location }
