# WinKero v0.1 — Verification & Test Report

Report date: **2026-08-14**  
Canonical scope: [`CANONICAL-SPEC.md`](CANONICAL-SPEC.md)  
Target: **Windows 11 Insider, x64, 28000-era or newer**  
Product version: **0.1.0 / v0.1**

## 1. Verification status at handoff

This repository was produced in a Linux-based ChatGPT execution container. That environment does **not** contain Visual Studio, MSBuild/WinUI tooling, PowerShell, or a usable .NET 11 SDK, and outbound binary downloads are blocked. Therefore:

- the Windows/WinUI application was **not compiled or launched in this container**;
- the C# automated test executables were **not executed in this container**;
- no Release binary folder is claimed as verified or supplied from this environment;
- source-level/static verification **was** executed repeatedly and is recorded below;
- the repository contains deterministic Windows build/test scripts plus automated and manual test suites intended to turn those checks into executable evidence on the target Insider machine.

This distinction is intentional. The canonical specification explicitly forbids claiming tests were run when they were not.

## 2. Dependency/upstream audit used by the implementation

The implementation-time audit selected and pinned:

| Component | Pin used by repository |
|---|---|
| Kero UX/reference baseline | `0.1.47` / `51d0cf75ef5634170bd3688731440122dfec5741` |
| .NET SDK | `11.0.100-preview.7.26381.103` |
| .NET runtime line | `11.0.0-preview.7.26381.103` |
| Windows App SDK | `2.4.0` |
| Windows SDK BuildTools | `10.0.28000.2526` |
| Windows Terminal reference | Preview `1.25.1912.0` / commit `1cea42d433253d95c4487a3037db48197b5e72f4` |
| Microsoft.Windows.Console.ConPTY | `1.25.260710002-preview` |
| EasyWindowsTerminalControl.WinUI | `1.0.20-beta.1` |
| Wrapper source reference | `36cbce3683e15e55995e5586a7271ff92a5956fd` |

Exact source links and update rationale are in [`DEPENDENCIES.md`](DEPENDENCIES.md) and [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).

## 3. Checks actually executed in the ChatGPT container

The following checks were run against the generated source tree during implementation and again during final hardening:

1. `git diff --check` after each major subsystem/hardening change.
2. Git worktree/branch/status inspection to keep implementation on `build/v0.1`.
3. XML parsing of WinUI XAML and project XML from Python during static verification.
4. JSON parsing of `global.json` and structural inspection of centrally pinned package versions.
5. Repository scans for unresolved `TODO`, `FIXME`, and `TBD` implementation markers in shipping source/tests.
6. Repository scans for forbidden product scope such as xterm.js/web terminal, AI automation, agent lifecycle/status, update UI, and alternate terminal backend markers.
7. Solution/project-path existence checks.
8. Source/reference inspection of the selected Windows Terminal/ConPTY/WinUI wrapper APIs before integration.
9. Static lifecycle review around pane reparenting, session switching, terminal disposal, dirty editor disposal, window closing, and state persistence.
10. ZIP/archive integrity verification at packaging time (recorded in the handoff response).

A repeatable PowerShell equivalent of the structural checks is included as [`scripts/Static-Audit.ps1`](scripts/Static-Audit.ps1).

### What these checks do *not* prove

They are not a C# compiler, XAML compiler, Windows linker, GPU/terminal runtime, UI Automation harness, or Insider OS smoke test. Passing static checks cannot be substituted for the Windows verification below.

## 4. Automated tests encoded in the repository

### Core tests — package-free test runner

`tests/WinKero.Core.Tests` currently contains **63 test cases** covering the deterministic/domain portions of the product, including:

- pane split/close/equalize/ratio/directional behavior and serialization;
- project/session/workspace state and rename retargeting;
- final-window persistence selection;
- dirty-editor close decisions;
- settings validation/migration/persistence recovery;
- shell profile validation/fallback logic;
- Git porcelain v2 parsing, Unicode/rename/conflict handling, structured commands;
- state-aware primary Git commit policy;
- diff parsing and edit eligibility;
- file/editor/search behavior;
- terminal-history sanitization, bounds, and search.

Run:

```powershell
 dotnet run --project tests/WinKero.Core.Tests/WinKero.Core.Tests.csproj -c Release
```

### Windows integration tests

`tests/WinKero.IntegrationTests` registers **22 integration tests** covering:

- Windows command-line quoting;
- cursor VT sequences;
- OSC title/current-directory metadata parsing;
- shell profile discovery/WSL parsing/path translation;
- elevation protocol framing/validation;
- one-shot ProcessHost descriptors;
- local Git repositories plus a local bare remote (no network credentials);
- clean/dirty external editor changes and large-file guardrails;
- file watcher change/rename coalescing;
- real ConPTY command prompt round trip/resize/exit;
- Windows PowerShell 5.1 Unicode round trip;
- repeated ConPTY create/destroy lifecycle.

Run:

```powershell
 dotnet run --project tests/WinKero.IntegrationTests/WinKero.IntegrationTests.csproj -c Release
```

### Published-layout / launch smoke

`tests/WinKero.SmokeTests` verifies:

- `WinKero.exe` exists in a published folder;
- helper executables are present in isolated helper subdirectories;
- file version begins with `0.1.0`;
- the published tree does not contain obvious WebView/xterm terminal dependencies;
- optionally, in an interactive Windows session, WinKero starts, remains alive, and exposes a top-level window within 15 seconds.

The Release publish script automatically runs the structural smoke. Interactive launch can additionally be requested with `--launch` / `WINKERO_SMOKE_LAUNCH=1`.

## 5. Required Windows Insider verification

On the intended Windows machine, from a clean source checkout:

```powershell
./scripts/Verify-Environment.ps1
./scripts/Static-Audit.ps1
./scripts/Build.ps1 -Configuration Debug
./scripts/Test.ps1
./scripts/Build.ps1 -Configuration Release -Publish
$env:WINKERO_SMOKE_LAUNCH = '1'
dotnet run --project tests/WinKero.SmokeTests/WinKero.SmokeTests.csproj -c Release -- --published ./artifacts/publish/win-x64 --launch
```

Then execute [`docs/manual-smoke-checklist.md`](docs/manual-smoke-checklist.md) on the same Insider machine. The checklist covers titlebar/snap/Mica, multiple windows, shell matrix, admin/UAC behavior, terminal input/copy/paste/find, pane lifecycle, Files/editor safety, Git/diff/remotes/conflicts, Info processes/ports, command palette/keyboard routing, Settings, persistence/corruption recovery, and soak testing.

Any compiler failure, failing automated test, or release-blocking manual item must be treated as a defect rather than waived to preserve a “finished” appearance.

## 6. Package lock-file status

The canonical spec requires generated `packages.lock.json` files where supported. They are **not fabricated in this handoff** because NuGet restore could not run in the Linux execution environment.

`scripts/Build.ps1` deliberately behaves as follows:

- if lock files exist, restore uses `--locked-mode`;
- on the first clean Windows restore, if no lock files exist, NuGet generates them and the script warns that they must be reviewed and committed before release.

Before treating a Windows build as release-verified, review and commit the generated lock files.

## 7. Known implementation constraints requiring targeted Windows validation

These are documented rather than hidden:

1. **Terminal font weight:** the selected Windows Terminal-derived WinUI wrapper exposes terminal palette, font family, font size, and cursor style, but its native theme call does not expose font weight. WinKero therefore applies the Font Weight setting to editor/diff surfaces and does not fake terminal-weight support.
2. **Terminal find:** the wrapper does not expose the full Windows Terminal native search surface. WinKero maintains a bounded, ANSI/OSC-sanitized mirror of terminal output and provides a real `Ctrl+Shift+F` output-search dialog. It searches captured output but does not claim native scrollback-selection/jump semantics.
3. **Live cwd/project re-rooting:** WinKero uses reliable OSC current-directory metadata when emitted and otherwise retains the strongest known starting/last-known directory. It intentionally does not infer cwd from arbitrary prompt text. Validate desired shells/profile integrations on the target machine.
4. **Drag whole session into split:** persisted pane descriptors are transferred into the target session. Because each session owns live terminal controls, moving a whole session subtree may recreate those terminal processes in the target workspace rather than transplant the existing ConPTY process/control instance. Dirty editor content is explicitly Save/Discard/Cancel guarded. Treat terminal-process continuity during this drag as a manual validation item, not a guaranteed invariant of v0.1.
5. **Windows-only platform APIs:** WinUI titlebar/snap, ConPTY rendering, UAC helper elevation, Recycle Bin, process tree/ports, and Windows shell discovery cannot be meaningfully runtime-tested from this Linux container.

## 8. Reliability fixes completed during hardening

The final hardening pass specifically addressed several failure modes that would otherwise be release blockers:

- switching projects/tabs no longer disposes inactive live session workspaces;
- layout-only pane rebuilds preserve live terminal/editor controls;
- WinUI visual-tree `Unloaded` events no longer incorrectly dispose reparented editor/diff controls;
- every destructive editor-close path shares Save / Discard / Cancel protection;
- dirty buffers survive file/folder rename and retarget their watcher/path in place;
- Git commit primary action follows actual staged/unstaged/conflict state;
- state is flushed **before** the first window-close request is allowed to destroy the final HWND; failure to persist leaves the window open rather than silently losing final workspace state;
- history persistence is bounded and sanitized before static restoration;
- helper executables publish self-contained into isolated subdirectories to avoid runtime-file collisions.

## 9. Handoff acceptance state

**Source completeness:** implemented to the approved v0.1 canonical Core scope, subject to Windows compilation/runtime verification.  
**Static verification in this environment:** executed.  
**Windows build:** not executable in this environment.  
**Automated C# tests:** encoded; not executed in this environment.  
**Manual Windows Insider smoke:** required before declaring the build release-verified.  
**Binary Release ZIP:** not produced here because doing so without a successful Windows build would be misleading.  
**Source ZIP:** produced and archive-verified at handoff.
