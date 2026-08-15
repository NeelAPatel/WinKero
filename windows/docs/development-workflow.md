# Development Verification Contract

This is the working contract for iterative WinKero changes.

## Authority

The developer's local Git working tree is authoritative. Chat-delivered patches are applied locally and verified from the resulting terminal output.

The developer decides when to create Git commits.

## Build

Use after meaningful implementation changes.

```powershell
dotnet build .\src\WinKero.App\WinKero.App.csproj -c Debug
```

Build is the normal incremental verification primitive.

## Rebuild / clean

Do not rebuild after every edit.

Use clean/rebuild when there is evidence of stale generated/XAML output, after project/package/configuration changes, when an incremental build appears stale, or at a larger verification checkpoint.

## Run

Run whenever runtime or visual behavior changed.

```powershell
& ".\src\WinKero.App\bin\Debug\net11.0-windows10.0.26100.0\win-x64\WinKero.exe"
```

Verification should use a concrete manual checklist for the feature being changed.

## Debugger

Use Visual Studio F5 or debugger-specific investigation for crashes, binding/resource problems, lifecycle issues, or state corruption that cannot be explained from normal logs.

A Debug build does not imply that a debugger must be attached.

## Tests

- **Targeted tests** during implementation for the changed model/service.
- **Relevant suite** after a logical feature segment.
- **Full `scripts/Test.ps1` suite** before declaring a feature segment verified or merge-ready.

```powershell
.\scripts\Test.ps1
```

The established passing suite remains the regression baseline; do not silently redefine "tests passing".

`scripts/Test.ps1` is fail-fast: each Core, Integration, and Smoke `dotnet` process must return exit code 0 or the script throws.

## Release

Use Release verification after substantial feature segments, before a merge/release checkpoint, or when DEBUG/RELEASE behavior differs.

```powershell
.\scripts\Build.ps1 -Configuration Release -Publish
```

## Running WinKero and build locks

Do not assume MSB3026/MSB3027/MSB3021 copy errors are code defects.

First check whether WinKero is holding build outputs:

```powershell
Get-Process WinKero -ErrorAction SilentlyContinue
```

Stop the app only when needed for build/rebuild:

```powershell
Get-Process WinKero -ErrorAction SilentlyContinue | Stop-Process -Force
```

## Iteration loop

1. Confirm branch/status.
2. Apply one logical patch.
3. `git diff --check`.
4. Build.
5. Run/manual check when behavior changed.
6. Run targeted/relevant tests.
7. Inspect `git diff`.
8. Developer decides whether the result deserves a commit.
9. Full tests at logical completion / merge readiness.
