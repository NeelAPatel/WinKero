[CmdletBinding()]
param([switch]$SkipEnvironmentCheck)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Invoke-TestProject([string]$Project, [string]$Name) {
    dotnet run --project $Project -c Release
    if ($LASTEXITCODE -ne 0) { throw "$Name tests failed with exit code $LASTEXITCODE." }
}
Push-Location $root
try {
    & "$PSScriptRoot/Static-Audit.ps1"
    if (-not $SkipEnvironmentCheck) { & "$PSScriptRoot/Verify-Environment.ps1" }
    Invoke-TestProject 'tests/WinKero.Core.Tests/WinKero.Core.Tests.csproj' 'Core'
    Invoke-TestProject 'tests/WinKero.IntegrationTests/WinKero.IntegrationTests.csproj' 'Integration'
    Invoke-TestProject 'tests/WinKero.SmokeTests/WinKero.SmokeTests.csproj' 'Smoke'
} finally { Pop-Location }
