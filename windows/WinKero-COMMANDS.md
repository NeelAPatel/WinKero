# WinKero Commands

Verification/iteration contract: `docs/development-workflow.md`

Run from:

```powershell
cd F:\LocalVSProj\WinKero\windows
```

## 3 commands to remember

```powershell
# Build
dotnet build .\src\WinKero.App\WinKero.App.csproj -c Debug

# Run built EXE
& ".\src\WinKero.App\bin\Debug\net11.0-windows10.0.26100.0\win-x64\WinKero.exe"

# Test everything
.\scripts\Test.ps1
```

## Build / Run / Debug

```powershell
# Build app only
dotnet build .\src\WinKero.App\WinKero.App.csproj -c Debug

# Full solution build
.\scripts\Build.ps1 -Configuration Debug

# Build + run
dotnet run --project .\src\WinKero.App\WinKero.App.csproj -c Debug

# Run without rebuilding
dotnet run --no-build --project .\src\WinKero.App\WinKero.App.csproj -c Debug

# Open solution in Visual Studio
start .\WinKero.slnx
```

Visual Studio:
- `F5` = run with debugger attached
- `Ctrl+F5` = run without debugger

`Debug` is a build configuration; it does not itself mean a debugger is attached.

## Publish / EXE

```powershell
# Create distributable Release build
.\scripts\Build.ps1 -Configuration Release -Publish

# Run published EXE
& ".\artifacts\publish\win-x64\WinKero.exe"
```

Published output:

```text
.\artifacts\publish\win-x64\
```

## Stop WinKero

```powershell
# Kill all running WinKero instances
Get-Process WinKero -ErrorAction SilentlyContinue | Stop-Process -Force

# See whether WinKero is running
Get-Process WinKero -ErrorAction SilentlyContinue
```

## Tests

```powershell
# Everything
.\scripts\Test.ps1

# Faster repeat test
.\scripts\Test.ps1 -SkipEnvironmentCheck

# Core only
dotnet run --project .\tests\WinKero.Core.Tests\WinKero.Core.Tests.csproj -c Release

# Integration only
dotnet run --project .\tests\WinKero.IntegrationTests\WinKero.IntegrationTests.csproj -c Release

# Smoke only
dotnet run --project .\tests\WinKero.SmokeTests\WinKero.SmokeTests.csproj -c Release

# Environment check
.\scripts\Verify-Environment.ps1

# Static audit
.\scripts\Static-Audit.ps1
```

## Clean / Reset Build Output

```powershell
# Normal clean
dotnet clean .\WinKero.slnx -c Debug

# Hard clean all bin/obj
Get-Process WinKero -ErrorAction SilentlyContinue | Stop-Process -Force

Get-ChildItem .\src,.\tests -Directory -Recurse -Force |
Where-Object { $_.Name -in @("bin", "obj") } |
Remove-Item -Recurse -Force

# Delete published artifacts
Remove-Item .\artifacts -Recurse -Force -ErrorAction SilentlyContinue
```

## Reset WinKero User Data

Runtime data:

```text
%LOCALAPPDATA%\WinKero
```

Safe reset with backup:

```powershell
Get-Process WinKero -ErrorAction SilentlyContinue | Stop-Process -Force

Rename-Item `
    "$env:LOCALAPPDATA\WinKero" `
    ("WinKero.backup-" + (Get-Date -Format "yyyyMMdd-HHmmss"))
```

Nuclear reset:

```powershell
Get-Process WinKero -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item "$env:LOCALAPPDATA\WinKero" -Recurse -Force
```

## Logs / Observation

```powershell
# Today's log
Get-Content `
    "$env:LOCALAPPDATA\WinKero\logs\winkero-$(Get-Date -Format yyyyMMdd).log" `
    -Tail 100

# Watch log live
Get-Content `
    "$env:LOCALAPPDATA\WinKero\logs\winkero-$(Get-Date -Format yyyyMMdd).log" `
    -Tail 100 `
    -Wait

# Startup timing log
Get-Content "$env:TEMP\winkero-startup.log"

# Clear startup timing log
Remove-Item "$env:TEMP\winkero-startup.log" -ErrorAction SilentlyContinue
```

RAM snapshot:

```powershell
Get-Process WinKero |
Select-Object `
    Id,
    @{Name="RAM_MB";Expression={[math]::Round($_.WorkingSet64 / 1MB, 1)}},
    Handles,
    @{Name="Threads";Expression={$_.Threads.Count}}
```

Watch RAM live:

```powershell
while ($true) {
    Get-Process WinKero -ErrorAction SilentlyContinue |
        Select-Object `
            Id,
            @{Name="RAM_MB";Expression={[math]::Round($_.WorkingSet64 / 1MB, 1)}},
            Handles,
            @{Name="Threads";Expression={$_.Threads.Count}}
    Start-Sleep 1
    Clear-Host
}
```

Stop with `Ctrl+C`.

Recent Windows crash events:

```powershell
Get-WinEvent -FilterHashtable @{
    LogName   = "Application"
    StartTime = (Get-Date).AddMinutes(-10)
} |
Where-Object { $_.Message -match "WinKero" } |
Select-Object TimeCreated, ProviderName, Id, LevelDisplayName, Message |
Format-List
```

## Git

```powershell
git status -sb
git diff
git diff --staged
git branch --show-current
git log --oneline --decorate -10
```

Undo/reset:

```powershell
# Undo one file
git restore .\path\to\File.cs

# Undo all unstaged tracked edits
git restore .

# Unstage everything
git restore --staged .

# Preview untracked deletion
git clean -nd

# Delete untracked files
git clean -fd

# Nuclear tracked-file reset
git reset --hard HEAD
```

## Everyday Loop

Normal development:

```powershell
Get-Process WinKero -ErrorAction SilentlyContinue | Stop-Process -Force
dotnet build .\src\WinKero.App\WinKero.App.csproj -c Debug
& ".\src\WinKero.App\bin\Debug\net11.0-windows10.0.26100.0\win-x64\WinKero.exe"
```

Before commit:

```powershell
Get-Process WinKero -ErrorAction SilentlyContinue | Stop-Process -Force
.\scripts\Test.ps1
git status -sb
```

Before distribution:

```powershell
Get-Process WinKero -ErrorAction SilentlyContinue | Stop-Process -Force
.\scripts\Test.ps1
.\scripts\Build.ps1 -Configuration Release -Publish
& ".\artifacts\publish\win-x64\WinKero.exe"
```
