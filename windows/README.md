# WinKero v0.1

WinKero is a Windows-native, terminal-centered project workspace inspired by and ported from [Kero](https://github.com/egoist/kero). It keeps the terminal as the center of gravity while adding persistent projects/sessions/panes plus Files, Git, Info, lightweight editing, diffs, command palette, and Windows-native shell profile management.

> Status: v0.1 source handoff. Windows compilation/runtime verification is intentionally reported separately in [`TEST-REPORT.md`](TEST-REPORT.md). The canonical scope is [`CANONICAL-SPEC.md`](CANONICAL-SPEC.md). This repository intentionally does **not** contain AI automation, agent lifecycle/status, updater/distribution infrastructure, localization, or alternative terminal backends.

## Target

- Windows 11 Insider builds current for August 2026 (28000-era or newer)
- x64
- Visual Studio 2026 Insiders with Desktop C++ and Windows App SDK workloads
- .NET SDK `11.0.100-preview.7.26381.103`
- Windows App SDK `2.4.0`
- Windows SDK BuildTools `10.0.28000.2526`

## Build

```powershell
./scripts/Verify-Environment.ps1
./scripts/Build.ps1 -Configuration Debug
./scripts/Test.ps1
```

For a Release folder:

```powershell
./scripts/Build.ps1 -Configuration Release -Publish
```

See [`BUILD.md`](BUILD.md), [`DEPENDENCIES.md`](DEPENDENCIES.md), [`TEST-REPORT.md`](TEST-REPORT.md), and the [`canonical spec coverage map`](docs/spec-coverage.md).

## Terminal implementation

WinKero has exactly one terminal implementation. `WinKero.Terminal.Native` wraps a WinUI host derived from the current Windows Terminal core through `EasyWindowsTerminalControl.WinUI`, while pinning Microsoft's official `Microsoft.Windows.Console.ConPTY` preview package. The wrapper exists so the application owns lifecycle, shell-profile, error-containment, and compatibility code instead of leaking third-party control details into the rest of the app. Current bridge limitations (including terminal font weight and native scrollback-search semantics) are documented rather than faked in `TEST-REPORT.md`.

## License

GPL-3.0. See [`LICENSE`](LICENSE) and [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).
