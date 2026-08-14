# Building WinKero v0.1

## Required host

WinKero is intentionally a Windows Insider/WinUI 3 project. The supported development host is Windows 11 x64 on a 28000-era or newer build.

Install:

1. Visual Studio 2026 Insiders.
2. .NET SDK `11.0.100-preview.7.26381.103` (or the exact newer version after deliberately updating `global.json`).
3. Windows SDK `10.0.28000.2526` or newer compatible Insider SDK.
4. Windows App SDK tooling for the pinned `2.4.0` package.
5. Git for Windows.
6. Optional for matrix testing: PowerShell 7, Git Bash, WSL distributions.

## Verify

```powershell
./scripts/Verify-Environment.ps1
```

The script rejects non-Windows hosts for the full application build, checks x64, the OS build, the exact .NET SDK pin, Git, optional shells, Windows SDK installation, and Visual Studio discovery.

## Restore/build

```powershell
./scripts/Build.ps1 -Configuration Debug
```

`Build.ps1` restores first. When generated lock files are present it uses locked restore. This source handoff intentionally does not fabricate lock files because the generation environment could not perform NuGet restore; the first successful Windows restore generates them and prints a review warning. To regenerate package locks intentionally after a dependency update:

```powershell
./scripts/Update-Dependencies.ps1 -Apply
```

Review the diff in `Directory.Packages.props`, all generated `packages.lock.json` files, `DEPENDENCIES.md`, and `THIRD_PARTY_NOTICES.md` before committing.

## Tests

```powershell
./scripts/Test.ps1
```

The Core test project is deliberately package-free and uses a deterministic in-repo test runner. Integration tests conditionally exercise Windows-only facilities and report skipped optional shell matrix entries instead of silently passing them.

## Release folder

```powershell
./scripts/Build.ps1 -Configuration Release -Publish
```

Output is under `artifacts/publish/win-x64/`. `WinKero.exe` is at the root; self-contained helpers are isolated under `helpers/process/` and `helpers/elevated/`. This is an unpackaged handoff folder, not installer/update infrastructure.

## Common failure modes

- **NETSDK1140 / target platform version errors**: the 28000 SDK is not installed/restored. Run `Verify-Environment.ps1`.
- **WinAppSDK XAML build failures**: use Visual Studio Insiders + the pinned .NET SDK; do not substitute an older MSBuild silently.
- **Terminal host package binding errors**: restore from a clean `obj/` directory and confirm `Microsoft.WindowsAppSDK=2.4.0`, `EasyWindowsTerminalControl.WinUI=1.0.20-beta.1`, and `Microsoft.Windows.Console.ConPTY=1.25.260710002-preview` in the assets file.
- **Git panel unavailable**: WinKero intentionally relies on the user's installed `git.exe`; install Git for Windows and restart.
