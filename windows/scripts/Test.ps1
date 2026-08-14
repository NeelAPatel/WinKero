[CmdletBinding()]
param([switch]$SkipEnvironmentCheck)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    & "$PSScriptRoot/Static-Audit.ps1"
    if (-not $SkipEnvironmentCheck) { & "$PSScriptRoot/Verify-Environment.ps1" }
    dotnet run --project tests/WinKero.Core.Tests/WinKero.Core.Tests.csproj -c Release
    dotnet run --project tests/WinKero.IntegrationTests/WinKero.IntegrationTests.csproj -c Release
    dotnet run --project tests/WinKero.SmokeTests/WinKero.SmokeTests.csproj -c Release
} finally { Pop-Location }
