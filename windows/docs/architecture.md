# WinKero architecture

The canonical specification is the source of truth. This document explains the implementation boundaries.

```text
WinKero.App (WinUI 3)
   ├─ WinKero.Core
   │   ├─ project/session/pane model
   │   ├─ settings + atomic persistence
   │   ├─ Git/diff/search/file/editor services
   │   └─ shell-profile and project-directory logic
   ├─ WinKero.Terminal.Native
   │   ├─ Windows Terminal-derived WinUI terminal control
   │   ├─ Microsoft.Windows.Console.ConPTY
   │   └─ terminal lifecycle / title / cwd / history adapter
   └─ WinKero.ElevatedHost
       └─ explicit UAC, authenticated named-pipe terminal broker
```

The UI never shells out through opaque command strings when a structured process API is available. Git is the exception by design: WinKero invokes the user's `git.exe` with `ProcessStartInfo.ArgumentList`, parses stable machine-readable output, and leaves credentials to the user's Git credential manager.

The pane tree is a persisted binary tree. Split nodes own orientation/ratio; leaves own exactly one terminal/file/diff content descriptor. Zoom is transient UI state and never rewrites the tree.

Terminal package-specific types are contained inside `WinKero.Terminal.Native`. The rest of the application sees only WinKero contracts.
