# WinKero v0.1 — Canonical Spec Coverage Map

This map ties the approved `CANONICAL-SPEC.md` to concrete source/test locations. **“Implemented” means source is present; it does not mean Windows runtime verification was executed in the ChatGPT Linux container.** Runtime status is tracked in `TEST-REPORT.md` and `manual-smoke-checklist.md`.

| Canonical area | Primary implementation | Automated verification | Windows manual verification |
|---|---|---|---|
| Native WinUI shell/titlebar/Mica | `src/WinKero.App/MainWindow.xaml(.cs)` | structural smoke | checklist §§1, 18 |
| Multi-window lifecycle | `App.xaml.cs`, `MainWindow.xaml.cs` | Core window-close persistence policy | §§1, 16 |
| Projects / session tabs / titles | `WorkspaceStateService`, `MainWindow.xaml.cs` | `WorkspaceStateTests` | §§2–3 |
| MRU tab switching | `MruService`, `MainWindow.xaml.cs` | Core state tests | §3 / §14 |
| Nested split pane tree | `PaneLayoutService`, `PaneWorkspaceControl` | `PaneLayoutTests` | §4 |
| Pane resize/focus/equalize/zoom | same | `PaneLayoutTests` | §4 |
| Tab/session drag-to-split | `MainWindow.xaml.cs`, `PaneWorkspaceControl` | deterministic pane-tree tests | §4; continuity limitation in `TEST-REPORT.md` |
| Embedded terminal / ConPTY | `WinKero.Terminal.Native`, `ConPtyProbe` | `ConPtyIntegrationTests` (Windows) | §§5–6 |
| Windows Terminal-derived native renderer | `TerminalHostControl`, package pin | published-layout smoke | §5 |
| PowerShell 5.1 / 7 / cmd / Git Bash | `WindowsShellDiscoveryService` | shell discovery + conditional integration | §6 |
| WSL profiles / path translation | `WindowsShellDiscoveryService`, `ShellWorkingDirectoryTranslator` | integration utility tests | §6 |
| Visual Studio developer shells | `WindowsShellDiscoveryService` | discovery tests where installed | §6 |
| Custom shell profiles | `ShellProfileService`, `SettingsWindow`, ProcessHost | profile + ProcessHost tests | §§6, 15 |
| Administrator shells / UAC | `Elevation/*`, `WinKero.ElevatedHost` | protocol tests | §7 |
| Shell picker/profile grouping | `MainWindow.xaml.cs`, `SettingsWindow.cs` | source/static audit | §§3, 6, 15 |
| Files tree / Git overlays | `FilesPanel`, `FileTreeService` | file/editor integration | §9 |
| File create/folder/rename/recycle | `FilesPanel` | watcher/editor integration | §9 |
| Rename propagation to open panes | `WorkspaceStateService`, `CodeEditorControl`, `DiffViewerControl` | `WorkspaceStateTests` | §9 |
| Lightweight editor | `CodeEditorControl`, `Editor/*` | `EditorTests`, integration tests | §10 |
| Find/replace/wrap/syntax highlighting | editor files above | Core editor tests | §10 |
| Dirty-buffer external conflict safety | `EditorDocumentService`, `CodeEditorControl` | integration tests | §10 |
| Save/Discard/Cancel close gate | `UnsavedClosePolicy`, `UnsavedChangesPrompt`, close paths | `UnsavedClosePolicyTests` | §§3–4, 10, 16 |
| Unified/split diff viewer | `DiffViewerControl`, `UnifiedDiffParser` | `DiffParsingTests` | §11 |
| Working/staged/historical diff rules | `DiffViewerControl`, Git service | diff + Git integration tests | §11 |
| Git porcelain/status/branch counts | `Git/*`, `GitPanel` | parser + Git integration | §12 |
| Stage/unstage/discard/conflicts | `GitService`, `GitPanel` | local-repo integration | §12 |
| State-aware commit workflow | `GitCommitPolicy`, `GitPanel` | `GitCommitPolicyTests` | §12 |
| Branch switch/create/filter | `GitPanel`, `GitService` | Git integration | §12 |
| Fetch/ff-only pull/push/publish/sync | `GitService`, `GitPanel` | local bare-remote integration | §12 |
| Stash/pop | same | local bare-remote integration | §12 |
| Recent commits / historical diff | `GitPanel`, `WorkspaceStateService` | parser/integration | §§11–12 |
| Info session/PID/cwd | `InfoPanel`, terminal runtime metadata | utility/integration | §13 |
| Process tree / terminate | `WindowsProcessTreeService`, `InfoPanel` | Windows integration where applicable | §13 |
| Listening ports | `WindowsPortInspectionService`, `InfoPanel` | Windows/manual | §13 |
| Command palette/file search | `CommandPaletteDialog`, `FuzzyPathSearch` | `SearchTests` | §14 |
| App theme / toolbar / fonts/sidebar | `SettingsWindow`, `AppSettings`, runtime apply paths | settings tests | §15 |
| Cursor shape/blink | terminal/theme settings | cursor utility tests | §§5, 15 |
| Terminal output history | `TerminalHistory`, terminal hosts | `TerminalHistoryTests` | §16 |
| Atomic settings/state persistence | `AtomicJsonStore`, persistence services | settings/persistence tests | §16 |
| Final-window state flush | `App.xaml.cs`, `MainWindow.xaml.cs`, `WindowClosePersistencePolicy` | `WindowClosePersistenceTests` | §16 |
| Error/log handling | `AppServices`, pane/panel error paths | source/static + targeted tests | all relevant sections |
| Dependency/version pinning | root build files, `DEPENDENCIES.md` | static audit | environment verification |
| Build/test/publish scripts | `scripts/` | static audit; Windows execution pending | sign-off |
| NEVER-scope exclusion | source tree + Settings surfaces | static forbidden-scope audit | §18 |

## Explicit non-claims

- No Windows binary is claimed verified until `Build.ps1`, `Test.ps1`, the interactive smoke, and the manual checklist run on the target Insider machine.
- No terminal font-weight support is claimed through the selected native bridge; editor/diff font weight is implemented and the limitation is surfaced in Settings.
- WinKero terminal find searches its bounded sanitized output mirror; it does not claim the wrapper exposes Windows Terminal's native scrollback search UX.
- Whole-session drag-to-split transfers pane descriptors and may recreate terminal processes in the destination session; dirty editors are guarded before the move.
