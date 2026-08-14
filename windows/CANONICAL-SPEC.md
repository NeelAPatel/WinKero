# WinKero v0.1 — Canonical Product & Build Specification

> **Status:** Review candidate  
> **Spec revision:** 2026-08-14-r2  
> **Project:** WinKero  
> **Product version:** `v0.1` (`0.1.0` internally)  
> **Reference app:** Kero by EGOIST  
> **Primary platform:** Windows 11 Insider builds current as of August 14, 2026  
> **Primary architecture:** x64  
> **Implementation style:** Native WinUI 3 + native Windows terminal stack; no web-shell UI

---

## 0. Read this first

This file is the **canonical source of truth for WinKero v0.1**.

It defines:

- what WinKero is;
- what is **CORE** and therefore required in v0.1;
- what is **DEFERRED** and therefore intentionally not required in v0.1;
- what is **NEVER** and must not be designed, stubbed, scaffolded, or revisited;
- the canonical UI/UX structure;
- Windows-specific adaptations of Kero behavior;
- terminal/shell behavior;
- Git, Files, Info, editor, diff, persistence, and settings behavior;
- the dependency/version policy;
- the architecture and reliability expectations;
- the minimum test/verification bar for the one-shot implementation.

### Approval protocol

**The user sending this `.md` file back into chat is the explicit approval signal.**

When that happens:

1. Treat this specification as approved and frozen for WinKero v0.1.
2. Re-audit versions and upstream sources before writing code.
3. Do not restart product brainstorming unless the re-audit uncovers a concrete blocker.
4. Produce the implementation as a real, coherent application — **not a visual mockup or partial shell**.
5. The quality target is metaphorically **“v0.9 quality shipped under the v0.1 version number.”**

---

# 1. Executive summary

## 1.1 Product definition

**WinKero is a Windows-native, terminal-centered project workspace inspired by and ported from Kero.**

The terminal remains the center of gravity. Files, Git, process/port inspection, lightweight editing, and diffs exist to support terminal-driven development without forcing the user into a full IDE.

WinKero should feel like:

> Windows Terminal + project/session persistence + Kero-style panes + lightweight Files/Git/Info tooling, expressed through modern WinUI 3 conventions.

It should **not** feel like:

- VS Code with a different skin;
- a web dashboard;
- Electron/xterm.js wrapped in WinUI;
- an AI coding-agent dashboard;
- a full IDE;
- a macOS UI copied pixel-for-pixel onto Windows.

## 1.2 Product principles

1. **Terminal first.**
2. **Native Windows behavior over macOS imitation.**
3. **Keep Kero's information architecture and workflows where they translate well.**
4. **Prefer WinUI 3 controls and Windows interaction conventions where the platform has a better native equivalent.**
5. **Explicit and inspectable Git actions; no opaque automation.**
6. **Fast startup, low UI noise, and low interaction latency.**
7. **No fake controls. If a button exists, it works.**
8. **No placeholder data in shipping views.**
9. **No feature is included implicitly just because upstream Kero later adds it.**
10. **Dependency versions are revalidated at implementation time and then pinned exactly.**

---

# 2. Scope status legend

| Status | Meaning |
|---|---|
| **CORE** | Required for WinKero v0.1. Missing it means the build is incomplete. |
| **DEFERRED** | Valid future WinKero feature, but intentionally outside v0.1. Architecture should not unnecessarily block it. |
| **NEVER** | Permanently out of scope for this project. Do not implement it, scaffold for it, add settings for it, or spend design effort on it. |
| **WINDOWS ADAPT** | Preserve the user-facing intent, but implement it using the Windows-native equivalent rather than copying macOS behavior. |

---

# 3. One-screen scope table

| Area | v0.1 status | What it means |
|---|---:|---|
| Native WinUI 3 shell | **CORE** | Real WinUI 3 application with Windows title bar/window behavior |
| Projects | **CORE** | Multiple project workspaces with independent state |
| Sessions/tabs | **CORE** | Multiple persistent session tabs per project |
| Split panes | **CORE** | Nested horizontal/vertical pane tree, focus/resize/zoom/equalize |
| Terminal | **CORE** | ConPTY + current Windows Terminal core/components |
| Multiple shell profiles | **CORE** | PowerShell 5.1, PowerShell 7, cmd, Git Bash, WSL, custom shells |
| Administrator shells | **CORE** | Explicit UAC-backed admin variants for applicable Windows shell profiles |
| Files panel | **CORE** | Project tree, Git status overlays, create/rename/trash/open actions |
| Lightweight editor | **CORE** | Edit/save/find/replace/syntax highlighting; no LSP |
| Git panel | **CORE** | Status, stage, unstage, discard, commit, branches, remotes, stash, history |
| Diff viewer | **CORE** | Unified/split, review/edit where safe, virtualized large diffs |
| Info panel | **CORE** | Current/project directory, processes, ports, quick actions |
| Command palette | **CORE** | Commands + open sessions + project-wide file search |
| Settings | **CORE** | Appearance, toolbar, color themes, fonts, sidebars, terminal, editor |
| Session restoration | **CORE** | Projects/tabs/panes/sidebar state/cwd; optional scrollback restoration |
| Multi-window | **CORE** | Independent windows restored separately |
| Browser panes | **DEFERRED** | Not part of v0.1 |
| Explorer “Open in WinKero” shell integration | **DEFERRED** | Useful later, not required for v0.1 |
| Large imported terminal-theme catalog | **DEFERRED** | Core gets functional light/dark theme selection, not hundreds of imported themes |
| Special terminal image-protocol parity/edge integrations | **DEFERRED** | Use what the selected current Terminal core supports; no bespoke Ghostty parity work in v0.1 |
| AI automation | **NEVER** | Do not implement or revisit |
| Agent lifecycle/status | **NEVER** | Do not implement or revisit |
| Updater/distribution infrastructure | **NEVER** | No updater, release channel, installer/update framework, Sparkle equivalent, etc. |
| Localization | **NEVER** | English only; do not build localization infrastructure |
| Alternative terminal backends | **NEVER** | One terminal implementation only; no backend picker/abstraction for alternatives |

---

# 4. Upstream reference baseline

## 4.1 Canonical Kero snapshot used for this specification

At spec-writing time, the current inspected Kero reference is:

- **Repository:** `egoist/kero`
- **Version:** `0.1.47`
- **Commit:** `51d0cf75ef5634170bd3688731440122dfec5741`
- **Release commit date:** 2026-08-13

### Pinned source links

- Repository: https://github.com/egoist/kero
- Pinned tree: https://github.com/egoist/kero/tree/51d0cf75ef5634170bd3688731440122dfec5741
- README: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/README.md
- Product principles: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/PRODUCT.md
- Changelog: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/CHANGELOG.md
- Projects/sessions: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/web/content/docs/projects.mdx
- Files/editor: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/web/content/docs/files.mdx
- Git panel: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/web/content/docs/git.mdx
- Processes/ports: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/web/content/docs/session-info.mdx
- Keyboard shortcuts: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/web/content/docs/shortcuts.mdx
- Configuration: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/web/content/docs/configuration.mdx

## 4.2 Build-time upstream recheck rule

Immediately before implementation begins:

1. Fetch the current `egoist/kero` `main` HEAD.
2. Compare it to the pinned `0.1.47` reference above.
3. Use newer upstream behavior **only when it refines an already-approved CORE feature**.
4. Do **not** automatically expand WinKero v0.1 because Kero gained a new feature after this spec was written.
5. Never reintroduce a **NEVER** feature even if upstream Kero heavily invests in it later.
6. Record the final reference commit in `DEPENDENCIES.md` / `THIRD_PARTY_NOTICES.md` inside the implementation.

---

# 5. Visual evidence supplied by the user

The following screenshots provided on 2026-08-14 are canonical UI/behavior evidence for the v0.1 design:

1. `Kero 2026-08-14 02.10.33.png` — Settings: Appearance, Colors, Font, Sidebar
2. `Kero 2026-08-14 02.11.07.png` — Settings: Preview, Terminal backend/cursor/font behavior
3. `Kero 2026-08-14 02.11.15.png` — Cursor-shape menu
4. `ChatGPT 2026-08-14 02.11.28.png` — Settings continuation: history/editor/automation/update sections
5. `Kero 2026-08-14 02.11.52.png` — Main project/sidebar/pane/Git workspace
6. `Kero 2026-08-14 02.12.08.png` — Branch-switcher flyout
7. `Kero 2026-08-14 02.12.17.png` — Left project sidebar
8. `Kero 2026-08-14 02.12.28.png` — Git panel
9. `Kero 2026-08-14 02.13.16.png` — Tab context menu
10. `Kero 2026-08-14 02.13.31.png` — Info panel
11. `Kero 2026-08-14 02.13.41.png` — Files panel

Screenshots define visual hierarchy and interaction intent. Upstream source/docs define behavior when screenshots alone are ambiguous.

---

# 6. Canonical application layout

## 6.1 Main window structure — CORE

```text
┌─────────────────────────────────────────────────────────────────────────────┐
│ Custom WinUI title bar / native Windows caption buttons                    │
├───────────────┬───────────────────────────────────────────┬─────────────────┤
│               │ Session / tab strip                       │                 │
│ Project       ├───────────────────────────────────────────┤ Right sidebar   │
│ sidebar       │                                           │                 │
│               │              Pane workspace               │ Info / Files /  │
│               │                                           │ Git             │
│               │                                           │                 │
│               ├───────────────────────────────────────────┤                 │
│               │ Git/project status toolbar                │                 │
├───────────────┴───────────────────────────────────────────┴─────────────────┤
│ Native window frame                                                        │
└─────────────────────────────────────────────────────────────────────────────┘
```

### Default layout metrics

These are implementation baselines, not arbitrary web layout values:

- Left project sidebar: ~`200 px` default; resizable; practical range ~`160–360 px`
- Right contextual sidebar: ~`340 px` default; resizable; practical range ~`280–520 px`
- Session/tab strip: compact native desktop density, approximately `34–38 px`
- Bottom toolbar: approximately `30–34 px`
- Pane headers: compact, approximately `28–32 px`
- Pane splitter hit target must be wider than its visible 1 px separator for usability

Exact DPI-scaled values may adjust during native testing, but the **relative visual density from Kero is intentional**.

## 6.2 Title bar — CORE / WINDOWS ADAPT

Do not copy macOS traffic lights.

Use:

- WinUI 3 custom title bar;
- native Windows caption buttons on the right;
- proper drag region;
- Windows snap-layout support;
- DPI-aware hit testing;
- maximize/restore/minimize/close behavior;
- Windows 11 rounded window behavior;
- system accent/high-contrast compatibility.

Preferred top-level backdrop when supported: **Mica**, with opaque theme-colored terminal surfaces.

## 6.3 Left project sidebar — CORE

Each project row contains:

- folder/project icon;
- project/session title;
- secondary session-count/status text;
- selected state;
- optional compact keyboard-position hint when appropriate.

Behavior:

- reorder projects;
- select project;
- create project;
- close project;
- rename project;
- restore automatic title;
- set/pin project directory;
- return to automatic project directory;
- collapse/hide sidebar;
- resize sidebar;
- restore width/state per window.

Bottom actions:

- **New project** (`+`)
- **Settings** (gear)
- Any extra control not positively identified from source/screenshots must not be invented solely to fill space.

## 6.4 Right contextual sidebar — CORE

Exactly three v0.1 primary sections:

1. **Info**
2. **Files**
3. **Git**

Use native WinUI selection controls (prefer `SelectorBar` or equivalent current WinUI control) rather than copying the exact macOS segmented-control visuals.

Behavior:

- one section active at a time;
- collapsible;
- resizable;
- selected section and width persisted per window;
- minimum width still keeps core workflows usable.

## 6.5 Bottom project/Git toolbar — CORE

Displays, when applicable:

- current Git branch;
- aggregate added line count;
- aggregate deleted line count;
- explicit clean/dirty state;
- entry point to branch switcher;
- entry point to Git panel.

Toolbar visibility setting:

- **Hide**
- **Auto** — only in Git repositories
- **Always Show** — show even outside a repo with a `No Git Repository` state

The state must never be color-only. Example: green indicator **plus** `Clean` text.

---

# 7. Project/session/pane model

## 7.1 Canonical object model — CORE

```text
Window
└── Project[]
    ├── ProjectDirectoryMode: Automatic | Pinned
    ├── ProjectDirectory
    ├── SelectedSessionId
    └── Session[]
        ├── TitleMode: Automatic | Manual
        ├── ManualTitle?
        └── PaneTree
            ├── SplitNode(horizontal|vertical, ratio)
            └── PaneNode
                ├── TerminalPane
                ├── FilePane
                └── DiffPane
```

Browser panes are not part of v0.1.

## 7.2 Projects — CORE

A project represents one piece of work, typically one repository.

Each project owns:

- sessions/tabs;
- pane layouts;
- project directory behavior;
- right-sidebar state;
- Git/file context;
- terminal cwd/session metadata.

### Automatic project directory

Default behavior:

1. Start from the focused terminal/foreground process current directory.
2. Walk upward to the nearest enclosing Git repository.
3. Use that repository root for Files/Git/Info.
4. If not inside a repository, use the live current directory.
5. If foreground work moves into another checkout/worktree, automatically re-root Files/Git/Info when safely detectable.
6. A manually pinned project directory always wins.

### Windows current-directory detection strategy

Use the strongest available source in this order:

1. terminal/shell-reported working-directory escape sequence when reliable;
2. foreground-process working directory through Windows process inspection;
3. last known shell cwd;
4. configured starting directory.

Do not silently jump project roots based on weak guesses.

## 7.3 Sessions/tabs — CORE

Each project supports multiple session tabs.

A session:

- has its own pane tree;
- starts with a terminal pane by default;
- has its own working-directory context;
- can be renamed manually;
- otherwise follows the terminal-reported automatic title;
- participates in MRU switching;
- persists layout metadata across relaunch.

### Tab context menu — CORE

Canonical commands:

- `Rename…`
- `Use Automatic Title`
- separator
- `Close`
- `Close Others`
- `Close Tabs to the Right`
- separator
- `Close Files`
- `Close Diffs`
- separator
- `Reveal in Explorer`
- `Copy Absolute Path`
- `Close All`

Items should enable/disable contextually.

Use native WinUI `MenuFlyout` behavior.

## 7.4 Tab switcher — CORE

- `Ctrl+Tab` opens an MRU tab switcher.
- It begins pointed at the previously used tab, enabling fast two-tab flipping.
- Keyboard-first.
- Dismiss on release/selection consistent with Windows desktop expectations.

## 7.5 Multi-window — CORE

WinKero supports multiple independent windows.

Each window owns:

- its own project list/order;
- selected project;
- left/right sidebar state;
- dimensions/position;
- selected right panel.

Each window is restored separately.

---

# 8. Pane workspace

## 8.1 Split layout — CORE

Support an arbitrary nested binary pane tree:

- split right;
- split left;
- split down;
- split up;
- resize with pointer;
- resize with keyboard;
- equalize sibling panes;
- directional focus;
- cyclic focus;
- close focused pane;
- pane zoom;
- exit pane zoom;
- preserve neighboring pane ratios when splitting one pane.

## 8.2 Pane header — CORE

Each visible pane has a compact header containing, as applicable:

- pane type/icon;
- live title;
- relevant split controls;
- close/action affordance where appropriate.

Focused pane:

- thin system-accent outline;
- stronger active title state;
- no large glow/shadow.

## 8.3 Drag-to-split — CORE

Support Kero's current behavior where dragging a tab/content onto the current tab workspace can create a split pane when the drop target indicates a split direction.

Use Windows drag/drop feedback and WinUI visuals rather than macOS drop styling.

## 8.4 Pane zoom — CORE

Zooming a pane temporarily fills the tab's content area without mutating the stored pane tree.

- obvious active zoom state;
- same command toggles it off;
- moving to another tab does not destroy the underlying layout.

---

# 9. Terminal subsystem

## 9.1 Selected terminal implementation — CORE

**One implementation only. No backend selector.**

Architecture:

```text
WinKero.App (WinUI 3 / C#)
        │
        ▼
WinKero.Terminal.Native bridge (C++/WinRT or equivalent native boundary)
        │
        ├── current Windows Terminal reusable terminal components
        └── ConPTY / pseudoconsole
                │
                └── selected shell/process
```

### Required characteristics

- native rendering;
- GPU acceleration where provided by current Terminal core;
- Unicode;
- emoji/fallback glyph handling supported by selected core;
- 24-bit color;
- VT input/output;
- selection;
- clipboard copy/paste;
- search;
- scrollback;
- reflow on resize where supported;
- mouse reporting;
- terminal hyperlinks;
- terminal title updates;
- keyboard protocols supported by the pinned Terminal core;
- accessibility/UI Automation exposure;
- current Windows Terminal renderer behavior rather than a custom partial VT renderer.

### Explicitly forbidden

- xterm.js as the shipping terminal;
- WebView2 terminal surface;
- spawning an external Windows Terminal window instead of embedding a pane;
- the obsolete `WindowsTerminal.WinUI3.Control` NuGet as the core implementation;
- alternate backend abstraction/picker.

## 9.2 Windows Terminal source policy

Reference source:

- https://github.com/microsoft/terminal

Microsoft describes key components as reusable for terminal implementations, including its text buffer, VT parser/emitter, rendering engine, and terminal UI architecture.

At implementation start:

1. inspect current `microsoft/terminal` `main` and latest stable/preview release;
2. choose the newest source snapshot that can be integrated and built reliably with WinKero's selected toolchain;
3. pin the exact commit SHA;
4. vendor/submodule only what is actually needed;
5. record the commit and license in `THIRD_PARTY_NOTICES.md`;
6. do not track floating `main` in reproducible builds.

Current upstream links:

- Repository: https://github.com/microsoft/terminal
- Releases: https://github.com/microsoft/terminal/releases
- ConPTY overview: https://learn.microsoft.com/en-us/windows/console/creating-a-pseudoconsole-session

## 9.3 Terminal lifecycle — CORE

Each terminal pane owns:

- one pseudoconsole session;
- shell/process ID;
- initial cwd;
- current known cwd;
- terminal title;
- renderer state;
- scrollback;
- shell profile ID;
- elevation state;
- exit state/code.

On normal app shutdown:

- child terminal processes end;
- process trees are not promised to survive WinKero exit;
- layout/session metadata is persisted;
- previous scrollback is persisted only when the user enables restore history.

On relaunch:

- fresh shell processes are created in remembered directories;
- pane layout is recreated;
- optionally restore old scrollback as static history above the fresh shell.

This matches Kero's conceptual model: **restored session context, not daemonized surviving processes**.

---

# 10. Shell profiles — CORE

## 10.1 Required built-in/detected profiles

WinKero must be able to spawn different shells from the new-session and split-pane UI.

Minimum profile set:

| Shell | Discovery / executable | v0.1 |
|---|---|---:|
| **PowerShell 7+** | `pwsh.exe` via PATH / known install locations | **CORE** |
| **Windows PowerShell 5.1** | `%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe` | **CORE** |
| **Command Prompt** | `%ComSpec%` / `cmd.exe` | **CORE** |
| **Git Bash** | Git for Windows installation / `bash.exe` | **CORE** |
| **WSL default distro** | `wsl.exe` | **CORE** |
| **Installed WSL distros** | enumerate via `wsl.exe --list --quiet` | **CORE** |
| **Custom shell/profile** | user-defined executable + args + cwd/env | **CORE** |

Missing optional shells are simply omitted or marked unavailable; they are not fatal.

## 10.2 New-session UX — CORE

Use a native WinUI `SplitButton`/`DropDownButton` pattern:

- main `+` action: open a new session using the configured default shell profile;
- dropdown: choose any detected/custom profile;
- profile menu shows an icon, display name, and optional `Administrator` variant;
- recent/default shell ordering is sensible and stable.

The same profile selection should be available when splitting a pane.

## 10.3 Default shell setting — CORE

Settings allows choosing the default shell profile.

If the chosen profile later disappears:

1. keep the preference visible as unavailable;
2. fall back safely to Windows PowerShell 5.1 or Command Prompt;
3. do not fail application startup.

## 10.4 Custom shell profiles — CORE

A custom shell profile stores:

- display name;
- executable path;
- argument list;
- optional starting directory;
- optional environment additions/overrides;
- icon behavior (system/executable icon by default);
- whether an administrator variant is permitted.

Use structured argument lists. Do not build executable command lines through unsafe string concatenation.

## 10.5 Canonical shell-launch UX — CORE

WinKero uses the **Windows Terminal mental model for shell/profile selection**, adapted to WinKero's `Project → Session → Pane` hierarchy.

The shell selector is not a separate modal workflow. It is integrated directly into the places where the user creates terminal work:

1. the **new-session `+` control** in the tab strip;
2. the **split-pane control** in an existing terminal pane;
3. **Settings → Terminal → Shell profiles** for configuration.

### New-session control

Use a native WinUI `SplitButton` pattern:

```text
┌──────────────────────────────────────────┐
│ [ PowerShell ] [ Git Bash ]      [+ ▾]  │
└──────────────────────────────────────────┘
```

Behavior:

- clicking the primary `+` action creates a new session with the configured **default shell profile**;
- clicking the dropdown arrow opens the shell-profile picker;
- selecting a profile immediately creates the new session — no intermediate confirmation dialog;
- keyboard navigation, Enter activation, Escape dismissal, and native WinUI focus behavior are required.

Conceptual picker structure:

```text
New Session
─────────────────────────────
★ PowerShell 7
  Windows PowerShell 5.1
  Command Prompt
  Git Bash

WSL
  Ubuntu
  Fedora
  Debian

Developer
  Developer PowerShell — VS 2026
  Developer Command Prompt — VS 2026

Administrator
  🛡 PowerShell 7
  🛡 Windows PowerShell 5.1
  🛡 Command Prompt
  🛡 Git Bash

Custom
  MSYS2 UCRT64
  My Custom Shell

─────────────────────────────
⚙ Configure shell profiles…
```

The exact group composition is data-driven. Empty groups are omitted.

## 10.6 Shell profile model — CORE

Shell profiles are **first-class persisted objects**, conceptually similar to Windows Terminal profiles but scoped to WinKero's project/session/pane workflows.

Canonical model:

```text
ShellProfile
├── Id
├── DisplayName
├── ExecutablePath
├── Arguments[]
├── StartingDirectoryPolicy
├── CustomStartingDirectory?
├── EnvironmentOverrides{}
├── IconSource
├── DiscoverySource
├── IsAutoDetected
├── IsAvailable
├── ShowInProfileMenu
├── SortOrder
├── SupportsElevation
└── IsDefault
```

### Profile categories

A profile is one of:

- **built-in/detected Windows shell**;
- **detected WSL distribution**;
- **detected developer shell**;
- **custom user profile**.

Do not duplicate the same logical profile solely to represent elevation. Administrator launch is a **launch mode** of an eligible profile, not a second stored profile.

## 10.7 Settings → Terminal → shell profiles — CORE

The Terminal settings page uses a Windows-native profile-management layout inspired by Windows Terminal, not a macOS settings clone.

Conceptual structure:

```text
Settings
│
├── Appearance
├── Colors
├── Font
├── Sidebar
├── Terminal
│   │
│   ├── Default profile
│   │      [ PowerShell 7             ▾ ]
│   │
│   ├── Shell profiles
│   │   PowerShell 7                  >
│   │   Windows PowerShell 5.1        >
│   │   Command Prompt                >
│   │   Git Bash                      >
│   │
│   │   WSL
│   │   Ubuntu                        >
│   │   Fedora                        >
│   │
│   │   Developer
│   │   Developer PowerShell — VS 2026 >
│   │
│   │   Custom
│   │   MSYS2 UCRT64                  >
│   │
│   └── [+ Add profile]
│
└── Text Editing
```

### Auto-detected profile editing

Auto-detected profiles remain visible and inspectable, but WinKero does not pretend to own the underlying installation.

For an auto-detected profile, Settings should show information such as:

- display name;
- resolved executable;
- generated arguments;
- availability;
- whether an Administrator launch mode is supported;
- whether it is shown in the profile picker;
- its order in the profile picker;
- `Set as Default` action.

Fields derived from the installed product may be read-only when editing them would create a misleading or fragile configuration.

### Profile ordering and visibility

Users can:

- reorder visible profiles;
- hide a detected profile from creation menus without deleting the underlying shell;
- restore hidden detected profiles;
- choose one profile as default.

This prevents the shell picker from becoming noisy on machines with many shells, WSL distributions, Visual Studio developer environments, previews, MSYS variants, or other tools.

A profile hidden from the creation menu may remain visible in Settings for management.

## 10.8 Custom-profile editor — CORE

`+ Add profile` opens a native WinUI profile editor.

Required fields and controls:

```text
Add Shell Profile

Name
[ MSYS2 UCRT64                     ]

Executable
[ C:\msys64\ucrt64.exe          ] [Browse…]

Arguments
[ --example-argument               ]

Starting directory
(•) Inherit from WinKero
( ) Custom
    [ C:\Code                     ]

Environment
┌──────────────────────────────────┐
│ VARIABLE       VALUE             │
│ FOO            bar               │
│                                  │
│ + Add variable                   │
└──────────────────────────────────┘

Icon
(•) Use executable/system icon
( ) Choose icon…

[✓] Allow Administrator launch mode

                         [Cancel] [Save]
```

Implementation rules:

- use executable path + structured argument list internally;
- do not persist one opaque shell command string;
- browse controls use native Windows file pickers;
- validate executable existence where possible without blocking save for intentionally dynamic paths;
- environment variables are stored as structured key/value pairs;
- custom starting directories support long paths and environment expansion where explicitly supported;
- invalid configuration produces a clear validation state rather than an app crash.

## 10.9 WSL profile UX — CORE

WSL distributions receive a dedicated logical group rather than several indistinguishable `WSL` entries.

Required generated profiles:

```text
WSL
  Default Distribution
  Ubuntu
  Fedora
  Debian
```

Conceptually:

```text
Ubuntu
Executable: wsl.exe
Arguments: -d Ubuntu
```

and:

```text
WSL — Default Distribution
Executable: wsl.exe
Arguments: [default-distribution invocation]
```

Rules:

- enumerate installed distributions;
- preserve their actual distribution names;
- omit unavailable distributions cleanly;
- refresh detection after relevant Settings actions or explicit rescan;
- do not label Linux `root` as Windows `Administrator`;
- Windows UAC elevation and Linux UID/root are separate concepts.

## 10.10 Visual Studio developer shells — CORE

When discoverable through reliable Visual Studio installation metadata/tooling, WinKero should automatically expose relevant developer environments, such as:

- `Developer PowerShell — Visual Studio 2026`;
- `Developer Command Prompt — Visual Studio 2026`.

These appear under a **Developer** profile group.

Requirements:

- use the actual detected Visual Studio instance/environment rather than hardcoded install paths;
- distinguish multiple installed Visual Studio instances when necessary;
- hide the group entirely when no valid developer shell is discoverable;
- treat these as implementations of the already-approved shell-profile system, not a separate feature subsystem.

## 10.11 Administrator launch mode — CORE

Eligible profiles expose an Administrator launch mode in the creation UI without creating duplicate persisted profiles.

Example logical relationship:

```text
PowerShell 7
├── Normal
└── Administrator
```

Creation picker presentation may group these variants:

```text
Administrator
  🛡 PowerShell 7
  🛡 Windows PowerShell 5.1
  🛡 Command Prompt
  🛡 Git Bash
```

Selecting one follows the elevation architecture in Section 11:

```text
explicit user action
→ UAC consent
→ WinKero.ElevatedHost
→ elevated ConPTY session
→ selected elevated shell
```

The resulting tab/pane must display a persistent shield/admin indicator and a clearly elevated title state.

## 10.12 Split-pane shell selection — CORE

The shell/profile picker used for **new sessions** is also the canonical source for **new split panes**.

Primary split action:

- creates a split using the **same shell profile** as the focused terminal;
- inherits/translates the focused terminal's current directory when safe;
- uses the user's preferred/default split direction where applicable, or the explicit direction of the clicked command.

The split dropdown exposes all directions:

- Split Right;
- Split Down;
- Split Left;
- Split Up.

Preferred mouse UX is native `MenuFlyoutSubItem`-style hierarchy rather than a modal configuration dialog:

```text
Split Right        >
Split Down         >
Split Left         >
Split Up           >

Each submenu:
    Same Profile
    ─────────────
    PowerShell 7
    Windows PowerShell 5.1
    Command Prompt
    Git Bash
    Ubuntu
    Fedora
    Developer PowerShell
    ...
```

`Same Profile` is first because it is the common case.

The command palette must expose equivalent split/profile actions for keyboard-first use.

## 10.13 Working-directory inheritance across shells — CORE

New sessions/splits should preserve context instead of unexpectedly dropping the user into a home directory.

### Same-platform shells

Example:

```text
PowerShell
C:\Code\WinKero\src
      ↓
Split → cmd
      ↓
C:\Code\WinKero\src>
```

For Windows-native profiles, inherit the focused terminal's known current directory whenever it is valid for the selected profile.

### Git Bash / MSYS-style shells

Translate Windows paths using the target environment's correct path semantics when the selected shell requires POSIX-style paths.

Example intent:

```text
C:\Code\WinKero\src
→ /c/Code/WinKero/src
```

Do not rely on naive string replacement when the selected environment provides a reliable conversion mechanism.

### WSL

Windows paths and WSL/Linux paths are not assumed interchangeable.

When creating a WSL pane from a Windows-native pane:

1. attempt reliable WSL-aware path translation for the selected distribution;
2. use the translated path when valid;
3. otherwise fall back to the selected WSL profile's configured/default starting directory;
4. never fabricate a Linux path from an uncertain mapping.

Likewise, when moving from WSL context to a Windows-native profile, translate only when a valid Windows path can be derived.

### Explicit custom start directory wins

A profile with an explicitly configured custom starting directory may override inherited cwd according to its profile policy.

The resulting behavior must be deterministic and documented in the profile editor.

## 10.14 Shell picker quality requirements — CORE

The profile picker is expected to remain usable on developer machines with many installed environments.

Required qualities:

- native WinUI styling and focus behavior;
- fast first open;
- stable ordering;
- default-profile star/indicator;
- distinct WSL/Developer/Administrator/Custom grouping;
- shell/executable icons where available;
- unavailable profiles clearly indicated in Settings but not allowed to launch;
- no duplicate generated entries for the same detected shell instance;
- no modal dialog for ordinary new-session creation;
- no modal dialog for ordinary split-pane creation;
- keyboard-accessible equivalent commands through command palette;
- profile-management entry point directly reachable from the picker.

The user-facing mental model should feel immediately familiar to Windows Terminal users while extending naturally into WinKero's persistent **projects, sessions, and arbitrary pane layouts**.

---

# 11. Administrator/elevated shells — CORE

## 11.1 Required behavior

Applicable Windows profiles can be launched explicitly as administrator variants, for example:

- `PowerShell 7 (Administrator)`
- `Windows PowerShell (Administrator)`
- `Command Prompt (Administrator)`
- `Git Bash (Administrator)`
- eligible custom Windows executables

WSL's Linux `root` is **not equivalent** to Windows UAC elevation. Do not label a normal WSL profile `Administrator` merely because its Windows host process is elevated.

## 11.2 Elevation architecture

A non-elevated WinKero process should not attempt to fake elevation inside its own token.

Use a small explicit elevated companion, e.g.:

```text
WinKero.exe
   │
   ├── normal ConPTY sessions
   │
   └── authenticated local IPC
          │
          ▼
WinKero.ElevatedHost.exe  ← UAC consent
          │
          └── elevated ConPTY + elevated shell
```

The elevated host must be narrowly scoped to terminal hosting/process operations required by WinKero.

## 11.3 Elevated-session UX and safety

- UAC prompt occurs only after explicit user action.
- Elevated panes show a persistent shield/admin indicator.
- Pane/tab titles clearly distinguish elevated shells.
- Never cache or store credentials.
- Never silently elevate a restored session during app startup.
- On relaunch, restore the pane/session metadata but require explicit user action to resume/recreate an elevated shell if doing so would trigger UAC.
- If UAC is denied, keep the UI stable and show a clear non-destructive error.
- Elevated process termination/inspection routes through the elevated host when required.

---

# 12. Files panel — CORE

## 12.1 Tree behavior

The Files panel is rooted at the resolved **Project Directory**, not blindly at every terminal `cd`.

Required behavior:

- project name/path header;
- expandable/collapsible directories;
- dotfiles/directories;
- long-path support;
- Unicode path support;
- junction/symlink-safe traversal;
- refresh when filesystem changes externally;
- Git-aware status presentation;
- ignored files dimmed/marked;
- compact dense rows;
- system/file-type-appropriate icons;
- context menus.

## 12.2 File/folder context menu — CORE

Canonical operations translated to Windows:

- `Open`
- `Open to the Side`
- `Open in Default App`
- `Reveal in Explorer`
- `Copy Path`
- `cd Here` — sends a safe directory-change command to the focused terminal using the active shell's quoting rules
- `New File…`
- `New Folder…`
- `Rename`
- `Move to Recycle Bin`

Deletion must go to Recycle Bin by default, not irreversible deletion.

## 12.3 Git state in Files — CORE

Within Git repositories:

- modified/untracked/staged/conflicted/ignored state must be visible;
- color may assist but never be the only state signal;
- badges/letters/icons supply redundant meaning;
- Git status data should be shared with the Git panel rather than re-running unrelated commands per row.

## 12.4 File watching — CORE

Use `FileSystemWatcher`/native change notification with debounce/coalescing.

Requirements:

- avoid refresh storms;
- handle rename pairs;
- handle deleted open files gracefully;
- do not overwrite dirty editor buffers;
- update tree and Git status after relevant changes.

---

# 13. Command palette and project-wide search — CORE

Use a native centered/flyout command surface with `AutoSuggestBox`-style interaction.

Searches:

1. application commands;
2. open projects/sessions/tabs;
3. project files.

Project-file search strategy:

- in Git repos, prefer a fast Git-aware listing that respects ignores (for example, `git ls-files` plus eligible untracked files);
- outside Git, maintain a debounced local file index;
- never block the UI thread enumerating a large tree.

Required qualities:

- fuzzy ranking;
- keyboard navigation;
- shortcut display;
- Enter executes/open selected item;
- Escape dismisses;
- current project context ranked first.

---

# 14. Lightweight editor — CORE

## 14.1 Product boundary

This editor exists for the file/change already being inspected.

It is **not an IDE**.

Explicitly absent:

- language server;
- IntelliSense/completion;
- semantic refactoring;
- project build system integration;
- extension marketplace.

## 14.2 Required editor features

- open text file in pane;
- edit;
- save;
- dirty state indicator;
- close/save/discard/cancel handling;
- find;
- find next/previous;
- find and replace;
- optional line wrapping;
- horizontal scroll when wrapping is disabled;
- syntax highlighting for common development text formats;
- external-change detection;
- large-file guardrails.

## 14.3 Syntax highlighting — CORE

Implement lightweight syntax coloring without importing a full IDE.

At minimum provide sensible highlighting for common WinKero use cases:

- C#
- XAML/XML
- JSON/JSONC
- JavaScript/TypeScript/TSX/JSX where practical
- Python
- PowerShell
- shell scripts
- HTML/CSS
- Markdown
- YAML
- TOML
- SQL
- fallback plain text

Highlighting must run off the UI thread for nontrivial content and apply incrementally/virtually where necessary.

## 14.4 External file changes — CORE

If an external process modifies an open file:

- **clean buffer:** refresh automatically/safely when WinKero regains focus or watcher confirms update;
- **dirty buffer:** never overwrite it automatically; show explicit `Reload / Keep Mine / Compare`-style choice.

Renaming a file/folder in the Files tree updates matching open pane paths.

---

# 15. Diff viewer — CORE

## 15.1 Required modes

- **Unified**
- **Split**
- **Review**
- **Edit** when the source is a live unstaged working-tree file

Rules:

- staged diffs are read-only;
- historical commit diffs are read-only;
- live unstaged worktree diffs may enter Edit mode;
- editing follows normal dirty-buffer save/discard handling;
- global preference remembers Unified/Split and Review/Edit where eligible.

## 15.2 Performance architecture

Diffs must be virtualized.

Use WinUI virtualization (`ItemsRepeater`/virtualized list strategy) and avoid materializing thousands of visual rows.

Required:

- async diff parsing;
- async syntax tokenization;
- no main-thread whole-file highlight pass;
- smooth scrolling on large diffs;
- cancellation when switching rapidly between files.

---

# 16. Git panel — CORE

The Git panel is a real local Git workflow surface, not merely `git status` output.

## 16.1 Git implementation rule

Use the user's installed `git.exe` and stable machine-readable output.

Prefer Git CLI over adding a second Git implementation/library.

Advantages:

- behavior matches the user's Git installation;
- credential manager remains the user's configured Git credential manager;
- worktrees/submodules/config behavior stays consistent with command line;
- fewer embedded dependencies.

WinKero never stores Git credentials.

## 16.2 Repository status/header — CORE

Show:

- repository/project name;
- path;
- current branch;
- upstream publication state;
- ahead/behind counts;
- refresh;
- filter;
- overflow menu;
- clean/dirty summary.

Useful machine-readable source:

```text
git status --porcelain=v2 -z --branch
```

## 16.3 Changed-file groups — CORE

Group separately:

- conflicts;
- staged changes;
- unstaged changes.

Actions:

- Stage (`+`)
- Unstage (`−`)
- Discard (`↺`)
- Mark Resolved / Stage for conflicts
- open diff
- open file
- open file to side

`Discard All Changes` requires explicit confirmation.

## 16.4 Diff commands — CORE

Use no external diff UI.

Examples:

- unstaged: `git diff --no-ext-diff ...`
- staged: `git diff --cached --no-ext-diff ...`
- historical: Git commit/tree diff commands appropriate to selected commit

Preserve filenames/renames/binary states accurately.

## 16.5 Commit workflow — CORE

Commit message field plus menu options:

- **Commit Staged**
- **Stage All & Commit** — stage tracked changes before commit
- **Amend Last Commit**
- **Stage All & Amend**

Rules:

- disable invalid operations;
- show Git error/output when meaningful;
- never rewrite/squash/force-push without explicit user command;
- preserve staged scope exactly for `Commit Staged`.

## 16.6 Recent commits — CORE

Show recent commit history with:

- commit subject;
- author;
- branch/ref chips;
- count indicator;
- timeline presentation;
- context actions:
  - Copy Commit Hash
  - Copy Commit Message
  - inspect diff as appropriate.

## 16.7 Branch switcher — CORE

Native flyout anchored to the branch control.

Required:

- immediately focused search box;
- live filter/fuzzy match;
- current branch checkmark;
- default branch badge;
- keyboard navigation;
- Enter switch;
- Escape dismiss;
- create-new-branch action;
- clear checkout errors.

Conceptual layout:

```text
[ Filter branches... ]

✓ current-branch
  main                         default
  feature/example
```

## 16.8 Remotes — CORE

Overflow menu actions:

- `Fetch`
- `Pull (Fast-forward Only)`
- `Push`
- `Publish Branch`
- `Sync Changes` = fast-forward pull then push
- `Stash All Changes` including untracked files
- `Pop Stash`

Safety rule:

- pull is fast-forward only by design;
- if merge/rebase is required, Git reports it and the user decides in the terminal;
- no automatic merge/rebase strategy selection.

## 16.9 Repository utilities — CORE

Overflow/context actions:

- `Copy Changed Paths`
- `Copy Repository Path`
- `Reveal Repository in Explorer`

If the project directory is not a Git repository:

- show `Initialize Repository`;
- run `git init` only after explicit user action.

## 16.10 Local test remote — required for tests

Git integration tests must use a local bare repository as a fake remote so fetch/push/pull/publish/sync can be tested without network credentials.

---

# 17. Info panel — CORE

The Info panel describes the **focused terminal session**, not merely the project.

## 17.1 Session header

Show:

- shell/session title;
- PID;
- elevation state when applicable;
- refresh action.

## 17.2 Directory section

Show separately:

- **Current Directory** — live shell/foreground-process cwd when it differs;
- **Project Directory** — Files/Git root;
- `(AUTO)` indicator when automatically resolved;
- explanation/help affordance.

Quick actions:

- `Explorer`
- `VS Code` if installed
- `Copy`

## 17.3 Processes — CORE

Show descendant processes of the focused terminal shell with:

- process name;
- PID;
- CPU percentage;
- resident/working-set memory;
- executable path when available.

Context actions:

- `Terminate` — graceful attempt where meaningful;
- `Force Kill` — explicit force termination;
- `Copy PID`;
- `Copy Executable Path`.

Windows implementation may use process-tree tracking/Job Objects plus native process queries.

Do not display processes that have already exited.

## 17.4 Ports — CORE

Show TCP listening ports owned by processes in the focused terminal process tree.

Include:

- port;
- owning process;
- PID;
- click to open `http://localhost:<port>/` in default browser;
- `Copy URL`;
- `Kill Process`.

Use Windows TCP-table APIs such as `GetExtendedTcpTable` or a correct equivalent rather than parsing localized command output.

Refresh while the Info panel is visible; pause expensive polling when hidden.

---

# 18. Settings — CORE

The Settings UI keeps the information hierarchy from Kero but uses WinUI 3 controls/styles.

**Do not include rows for NEVER features.**

Therefore there is:

- no Language section;
- no AI section;
- no Updates section;
- no terminal backend selector.

## 18.1 Appearance

### App theme

Choices:

- System
- Light
- Dark

Use a native WinUI interpretation of the three visual preview cards from Kero.

### Toolbar visibility

Choices:

- Hide
- Auto
- Always Show

## 18.2 Colors

Separate selection for:

- Dark theme
- Light theme

Core requirement is functional light/dark theme selection, not hundreds of imported Ghostty themes.

Theme affects coherently:

- terminal palette;
- editor/diff syntax colors;
- app pane surfaces where appropriate;
- selection/focus colors while still respecting Windows system accessibility.

## 18.3 Font

Settings:

- terminal/editor/diff font family;
- font size;
- font weight;
- live preview.

### Font distribution constraint

Do not embed/share third-party font files in the generated artifact.

Preferred default resolution:

1. `JetBrains Mono` if installed;
2. `Cascadia Mono` if installed;
3. `Consolas` fallback.

The family picker lists installed monospace fonts.

### Font size

Canonical range based on upstream behavior:

- approximately `8–32 pt`
- default around `13 pt`

### Font weight

Replace the macOS-specific “Thicken font strokes” behavior with a Windows-native font-weight setting.

Prefer a discrete WinUI `ComboBox` such as:

- Light
- Regular
- Medium
- SemiBold
- Bold

Only expose weights supported cleanly by the terminal renderer/font.

## 18.4 Sidebar

- separate sidebar font size;
- approximately `9–18 pt` range;
- default around `14 pt`;
- applies coherently to both sidebars.

## 18.5 Live preview

Required.

The preview updates live for:

- dark/light theme selection;
- font family;
- font size;
- font weight;
- cursor shape;
- cursor blinking.

## 18.6 Terminal settings

Required:

- default shell profile;
- manage custom profiles;
- cursor shape:
  - Block
  - Bar
  - Underline
- blink cursor toggle;
- restore session history on relaunch;
- terminal font settings via shared Font section.

No backend selector.

## 18.7 Text editing

- `Wrap lines to editor width` toggle.

## 18.8 Reset

- `Reset to Defaults` action;
- confirmation before destructive settings reset if needed;
- does not delete user projects/files.

---

# 19. Appearance and styling canon

## 19.1 Overall character

WinKero should be:

- calm;
- precise;
- dark-first but fully light-mode capable;
- dense;
- native;
- low-noise;
- developer-focused without “developer dashboard” decoration.

## 19.2 WinUI-first interpretation

Preserve **feature set and hierarchy**, but lean into WinUI 3 for visual/control implementation.

Preferred native controls/patterns where applicable:

- `TabView` for sessions/tabs if it can satisfy required behavior cleanly;
- `TreeView` for Files;
- `SelectorBar` for Info / Files / Git;
- `MenuFlyout` for context menus;
- `Flyout` / `TeachingTip` / current native popup patterns;
- `AutoSuggestBox` for search/filter surfaces;
- `SplitButton` / `DropDownButton` for shell/new-session actions;
- `ToggleSwitch` for boolean settings;
- `ComboBox` for enum settings;
- `Slider`/`NumberBox` where appropriate;
- `ContentDialog` for destructive confirmations;
- `InfoBar` for recoverable errors/warnings;
- `ItemsRepeater`/virtualization for large diffs and lists;
- `ProgressRing` only for actual asynchronous work.

Do not use external UI libraries merely to imitate macOS controls.

## 19.3 Typography

Application UI:

- **Segoe UI Variable** / Windows default UI typography.

Terminal/editor/diff:

- selected monospace family.

Typography should remain compact; avoid oversized headings.

## 19.4 Color/state rules

- System accent color is the default WinUI active/focus accent.
- Focused terminal pane gets a thin accent outline.
- Selected project/tab uses muted filled selection.
- Git semantic states may use color but always pair it with text/icon/badge.
- Clean state: semantic green indicator + `Clean`.
- Avoid gradients, glows, glass-card dashboards, and heavy shadows.

## 19.5 Surfaces

- Main chrome may use Mica when supported.
- Terminal panes should remain visually stable/opaque to preserve palette accuracy.
- Sidebars use subtle layered WinUI surfaces.
- Separators are thin and low contrast.
- Floating menus/flyouts use native Windows rounded styling.

## 19.6 Icons

Prefer:

- Segoe Fluent Icons / WinUI `SymbolIcon`/`FontIcon` for app actions;
- Windows shell/file icons where appropriate for file types;
- no bundled Material icon font dependency solely to clone Kero.

---

# 20. Keyboard UX

## 20.1 Core principle

macOS Kero can use Command without stealing terminal control sequences. Windows cannot simply replace every Command shortcut with Ctrl because shells/TUIs depend heavily on Ctrl combinations.

**WinKero must avoid consuming common terminal control sequences when a terminal pane has focus.**

Therefore Windows mappings intentionally favor `Ctrl+Shift`, `Alt`, and standard Windows Terminal conventions.

## 20.2 Proposed canonical defaults

These may receive minor conflict adjustments during implementation, but the behavior set itself is fixed.

| Action | WinKero default |
|---|---|
| Command palette | `Ctrl+Shift+P` |
| New session | `Ctrl+Shift+T` |
| Close focused pane | `Ctrl+Shift+W` |
| Tab switcher (MRU) | `Ctrl+Tab` |
| Previous tab in MRU switcher | `Ctrl+Shift+Tab` |
| Switch to tab 1–9 | `Ctrl+1`–`Ctrl+9` if not consumed by focused terminal mode; otherwise app command routing equivalent |
| New project | `Ctrl+Alt+N` |
| New window | `Ctrl+Shift+N` |
| Next/previous tab | `Ctrl+PageDown` / `Ctrl+PageUp` |
| Toggle left sidebar | `Ctrl+Shift+B` |
| Toggle right sidebar | `Ctrl+Alt+B` |
| Files panel | `Ctrl+Shift+E` |
| Git panel | `Ctrl+Shift+G` |
| Info panel | `Ctrl+Shift+I` |
| Split pane | `Alt+Shift+D` (Windows Terminal convention) |
| Split down | `Alt+Shift+-` or context/command palette if conflict-free mapping is preferable |
| Pane focus direction | `Alt+Arrow` where terminal application compatibility permits; otherwise configurable app-level chord |
| Toggle pane zoom | `Ctrl+Shift+Enter` |
| Equalize panes | command palette + a conflict-free default |
| Editor Save | `Ctrl+S` |
| Editor Find | `Ctrl+F` |
| Editor Find/Replace | `Ctrl+H` |
| Terminal Find | `Ctrl+Shift+F` |
| Settings | `Ctrl+,` when application command routing is safe, otherwise command palette |

### Routing rule

When a shortcut would conflict with a terminal/TUI control sequence:

- preserve terminal input by default;
- expose the WinKero action through command palette/menu;
- only consume the app shortcut when it is an intentional WinKero chord.

---

# 21. Persistence and state restoration — CORE

## 21.1 Storage location

Use a simple, inspectable LocalAppData layout, for example:

```text
%LOCALAPPDATA%\WinKero\
├── settings.json
├── state.json
├── state.backup.json
├── history\
│   └── <terminal-id>.jsonl-or-binary
└── logs\
```

Exact filenames may change, but responsibilities must remain separated.

No SQLite unless a concrete measured need appears.

## 21.2 Persisted settings

Persist:

- appearance mode;
- dark/light terminal theme selections;
- toolbar visibility;
- terminal/editor/diff font family;
- font size;
- font weight;
- sidebar font size;
- default shell profile;
- custom shell profiles;
- cursor shape;
- cursor blinking;
- restore-history toggle;
- editor line-wrap setting.

## 21.3 Persisted window/project/session state

Persist:

- every window;
- window size/position/maximized state where safe;
- project order;
- selected project;
- project manual/automatic title;
- pinned/automatic project directory;
- session/tab order;
- selected session;
- manual/automatic tab titles;
- pane tree;
- split orientations and ratios;
- focused pane;
- pane type/path/terminal profile metadata;
- left/right sidebar visibility;
- sidebar widths;
- selected right panel;
- diff mode preferences.

## 21.4 Scrollback restoration

Off by default.

When enabled:

- save bounded scrollback securely under LocalAppData;
- document that terminal output may contain secrets;
- restore it as static history before the new shell's output;
- cap size per terminal and globally to avoid unbounded disk growth.

## 21.5 Atomic writes and corruption handling

State writes must be crash-resistant:

1. serialize to temp file;
2. flush;
3. atomically replace current file where possible;
4. retain a last-known-good backup;
5. validate version/schema on load;
6. fall back to backup or fresh state if corrupted;
7. never block startup forever on malformed user state.

State schema must include a version number and explicit migrations from any schema created during v0.1 development.

---

# 22. Error handling and destructive actions

## 22.1 General rule

Errors should preserve the user's terminal/project context whenever possible.

Use:

- `InfoBar` for recoverable nonmodal errors;
- `ContentDialog` for destructive confirmation;
- pane-local retry states for terminal/editor failures;
- detailed log file for diagnostics.

## 22.2 Destructive operations requiring confirmation

At minimum:

- Discard All Git changes;
- discard unsaved editor changes;
- destructive file overwrite/replace conflicts;
- Reset to Defaults where it would erase user custom settings/profiles.

Single-file Git discard should be clearly marked as destructive and may use confirmation based on final UX testing.

## 22.3 Fail-safe examples

- Missing Git executable → Git panel explains Git is unavailable; terminal still works.
- Deleted project directory → project remains visible with recovery/reselect path action.
- Shell executable missing → profile shown unavailable; choose fallback.
- Terminal bridge crashes → pane displays error/restart action; app shell should survive if technically possible.
- UAC denied → admin shell creation fails cleanly; no zombie pane.
- Corrupt settings/state → backup/default recovery; do not crash loop.
- File disappears while open → editor keeps buffer and reports missing source.

---

# 23. Security boundaries

## 23.1 Shell/process execution

- Never concatenate untrusted paths into a shell command when a structured process API is available.
- Use explicit executable + argument arrays.
- Quote shell-specific `cd` commands correctly when shell input is intentionally generated.
- Preserve environment without leaking WinKero-internal runtime variables unnecessarily.

## 23.2 Git

- Use user's `git.exe`.
- Use user's configured credential manager.
- Never store Git passwords/tokens.
- No silent force pushes.
- No silent history rewriting.
- Fast-forward-only pull in the GUI.

## 23.3 Elevated helper

- minimal API surface;
- local authenticated IPC only;
- no general arbitrary privileged RPC exposed to other processes;
- explicit UAC per elevation lifecycle;
- clearly marked elevated panes.

## 23.4 Terminal clipboard behavior

Follow current Windows Terminal safety behavior where possible.

At minimum:

- normal user-driven copy/paste works;
- terminal-initiated clipboard read/write sequences must follow the security behavior of the pinned Terminal core and must not silently weaken its safeguards.

---

# 24. Performance expectations

No hard marketing benchmark is promised before Windows measurement, but the architecture must avoid known performance traps.

Required design choices:

- no terminal rendering in WebView2;
- no whole-app polling loops when panels are hidden;
- debounce filesystem refresh;
- async Git operations;
- cancellable branch/file search;
- virtualized file/diff/commit lists;
- lazy terminal renderer activation for hidden/restored panes when practical;
- keep terminal redraws off unrelated UI paths;
- avoid loading every restored pane into GPU resources before it is first needed;
- never syntax-highlight huge files synchronously on the UI thread.

Performance regressions that freeze input or scrolling are release blockers.

---

# 25. Dependency/toolchain policy

## 25.1 Canonical philosophy

> **If a newer compatible platform/library release exists, prefer it unless a concrete blocker forces an older version.**

This includes stable, preview, beta, experimental, and Insider-era tooling when the newer release is genuinely newer and appropriate.

However:

- do not use a lower-numbered experimental package just because its label says “experimental” when a newer higher version supersedes it;
- do not float package versions;
- do not blindly add dependencies for functionality already cleanly provided by .NET/WinUI/Win32;
- every selected version is pinned after the build-time audit.

## 25.2 Version audit date

The following baseline is current **as of 2026-08-14** and must be rechecked immediately before implementation.

| Component | Baseline selected now | Policy at implementation start |
|---|---:|---|
| Windows App SDK | **2.4.0** | Replace with newer compatible version if one exists |
| WinUI 3 | Provided through current Windows App SDK component graph | Use newest compatible WinUI component; do not force unsupported package mixing |
| .NET SDK | **11.0.100-preview.7.26381.103** | Use newer .NET 11 preview/RC/stable if published and compatible |
| .NET Runtime | **11.0.0-preview.7.26381.103** | Follow selected SDK/runtime line |
| C# | **C# 15 preview** | Use latest language version supported by selected SDK |
| Windows SDK | **10.0.28000.2526** | Use a newer Insider/public SDK if published and compatible |
| Windows App target | Windows 11 Insider / 28000-era+ | Do not optimize for Windows 10 compatibility |
| Visual Studio | Latest **Visual Studio Insiders** build compatible with selected stack | Use current Insiders build at implementation time |
| Architecture | x64 | Keep x64 as v0.1 shipping architecture |
| Windows Terminal source | current compatible source snapshot, commit pinned at build time | Re-audit `microsoft/terminal`, then pin exact commit |

## 25.3 Primary source links

### Windows App SDK / WinUI 3

- Windows App SDK releases: https://github.com/microsoft/WindowsAppSDK/releases
- Windows App SDK 2.4.0 release: https://github.com/microsoft/WindowsAppSDK/releases/tag/v2.4.0
- NuGet package: https://www.nuget.org/packages/Microsoft.WindowsAppSDK/2.4.0
- WinUI 3 docs: https://learn.microsoft.com/en-us/windows/apps/winui/winui3/
- Windows App SDK docs: https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/

### .NET 11 / C#

- .NET 11 downloads: https://dotnet.microsoft.com/en-us/download/dotnet/11.0
- .NET 11 release metadata: https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/11.0/releases.json
- .NET release notes repository: https://github.com/dotnet/core/tree/main/release-notes/11.0
- C# “what's new”: https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/

### Windows SDK / Insider-era APIs

- Windows SDK overview: https://learn.microsoft.com/en-us/windows/apps/windows-sdk/
- Windows SDK release notes: https://learn.microsoft.com/en-us/windows/apps/windows-sdk/release-notes
- Windows SDK BuildTools NuGet: https://www.nuget.org/packages/Microsoft.Windows.SDK.BuildTools/10.0.28000.2526

### Visual Studio

- Visual Studio Insiders: https://visualstudio.microsoft.com/insiders/

### Terminal / ConPTY

- Windows Terminal repo: https://github.com/microsoft/terminal
- Windows Terminal releases: https://github.com/microsoft/terminal/releases
- ConPTY pseudoconsole docs: https://learn.microsoft.com/en-us/windows/console/creating-a-pseudoconsole-session

## 25.4 Expected project pinning files

Implementation must include:

- `global.json` — exact .NET SDK pin, prerelease enabled;
- `Directory.Packages.props` — central package versions;
- `packages.lock.json` — locked NuGet graph where supported;
- `Directory.Build.props` — common Windows/WinUI settings;
- `DEPENDENCIES.md` — selected versions + update rationale;
- `THIRD_PARTY_NOTICES.md` — upstream licenses/commits;
- `scripts/Update-Dependencies.ps1` — reports/updates candidate newer versions;
- `scripts/Verify-Environment.ps1` — validates SDK/VS/Windows prerequisites.

CI should restore in locked mode after lock files are generated.

## 25.5 Target-framework/project baseline

Expected shape, subject to the build-time compatibility audit:

```xml
<TargetFramework>net11.0-windows10.0.28000.0</TargetFramework>
<UseWinUI>true</UseWinUI>
<WindowsPackageType>None</WindowsPackageType>
<RuntimeIdentifier>win-x64</RuntimeIdentifier>
<LangVersion>preview</LangVersion>
```

And, when required by the selected SDK graph:

- exact `WindowsSdkPackageVersion` / Windows SDK package pin;
- Windows App SDK self-contained settings appropriate for unpackaged execution.

Do not blindly copy these values if the newer audited toolchain changes the supported property contract.

## 25.6 Packaging stance

Updater/distribution infrastructure is **NEVER**.

For v0.1 development/delivery, use an **unpackaged x64 application** that can be launched directly.

A Release build may be self-contained as a folder/zip for handoff. That is an artifact, not a distribution/update system.

No installer/update service is required or desired.

---

# 26. Dependency minimization

Prefer the platform/BCL before adding packages.

### Intentionally avoid unless proven necessary

- LibGit2Sharp — use `git.exe` instead;
- Electron/WebView terminal stacks;
- ReactiveUI solely for MVVM;
- large DI frameworks solely for service location;
- UI component suites solely for styling;
- alternate terminal controls;
- SQLite for simple v0.1 state;
- icon-font packages solely to reproduce Kero's Material icons.

A new dependency needs a concrete justification in `DEPENDENCIES.md`.

---

# 27. Proposed solution architecture

```text
WinKero/
├── WinKero.slnx
├── global.json
├── Directory.Build.props
├── Directory.Packages.props
├── README.md
├── LICENSE
├── DEPENDENCIES.md
├── THIRD_PARTY_NOTICES.md
├── docs/
│   └── architecture.md
├── scripts/
│   ├── Verify-Environment.ps1
│   ├── Update-Dependencies.ps1
│   ├── Build.ps1
│   └── Test.ps1
├── src/
│   ├── WinKero.App/                 # WinUI 3 application
│   ├── WinKero.Core/                # models + non-UI domain/services
│   ├── WinKero.Terminal.Native/     # native Windows Terminal/ConPTY bridge
│   └── WinKero.ElevatedHost/        # narrowly scoped UAC helper
└── tests/
    ├── WinKero.Core.Tests/
    ├── WinKero.IntegrationTests/
    └── WinKero.SmokeTests/
```

Exact project count may be adjusted for build-system realities, but responsibilities must remain isolated.

## 27.1 `WinKero.App`

Owns:

- WinUI views;
- window lifecycle;
- visual state;
- command routing;
- drag/drop;
- native menus/flyouts/dialogs;
- accessibility labels;
- mapping domain state to UI.

## 27.2 `WinKero.Core`

Owns platform-independent or mostly platform-neutral logic:

- project/session/pane models;
- pane tree mutations;
- settings schema;
- persistence schema/migrations;
- Git porcelain parsing and command orchestration interfaces;
- project-directory resolution;
- shell profile models/discovery orchestration;
- file-index/search ranking;
- diff parsing models;
- MRU state;
- validation.

## 27.3 `WinKero.Terminal.Native`

Owns:

- Windows Terminal component integration;
- ConPTY lifecycle;
- terminal renderer hosting;
- input/output bridge;
- title/cwd event propagation;
- resize;
- clipboard/selection hooks;
- terminal accessibility bridge;
- renderer error containment where practical.

## 27.4 `WinKero.ElevatedHost`

Owns only privileged operations required for:

- elevated pseudoconsole creation;
- elevated shell lifecycle;
- permitted elevated process inspection/termination.

It is not a general command-execution daemon.

---

# 28. Core services

Expected responsibilities include:

- `ProjectService`
- `SessionService`
- `PaneLayoutService`
- `TerminalSessionService`
- `ShellProfileService`
- `ElevationService`
- `ProjectDirectoryResolver`
- `FileTreeService`
- `FileWatchService`
- `EditorDocumentService`
- `GitService`
- `DiffService`
- `ProcessTreeService`
- `PortInspectionService`
- `CommandPaletteService`
- `SettingsService`
- `StatePersistenceService`
- `ThemeService`

Names may vary, but avoid giant god-classes.

Each service should have one clear responsibility and testable boundaries.

---

# 29. Licensing and attribution

## 29.1 Kero

Upstream Kero is GPLv3 licensed.

- Repository: https://github.com/egoist/kero
- License: https://github.com/egoist/kero/blob/51d0cf75ef5634170bd3688731440122dfec5741/LICENSE

Because WinKero is explicitly a port based on Kero's project and may translate/reuse implementation concepts/source, **WinKero v0.1 should preserve GPLv3 licensing unless a qualified legal review establishes a different compliant path.**

## 29.2 Windows Terminal

Windows Terminal source is MIT licensed.

- Repository: https://github.com/microsoft/terminal
- License: https://github.com/microsoft/terminal/blob/main/LICENSE

Any vendored source must preserve required notices.

## 29.3 Third-party notices

The repository must include a clear `THIRD_PARTY_NOTICES.md` recording:

- dependency/source name;
- version or commit SHA;
- license;
- source URL;
- whether code is vendored or package-restored.

---

# 30. Testing and reliability bar

This is not a prototype acceptance bar.

A successful one-shot implementation must include real automated verification and a reproducible manual smoke checklist.

## 30.1 Unit tests — required

### Pane/layout

- split right/left/up/down;
- nested splits;
- close leaf and collapse parent;
- preserve sibling ratios;
- equalize;
- zoom does not mutate persisted tree;
- serialize/deserialize tree.

### Project/session state

- project ordering;
- selected project/session;
- manual/automatic titles;
- pinned/automatic project directory;
- MRU tab ordering;
- multi-window persistence.

### Settings

- defaults;
- range validation;
- missing/unknown fields;
- corrupt file fallback;
- schema migration;
- custom shell profile validation.

### Shell discovery

- Windows PowerShell path;
- PowerShell 7 discovered/not discovered;
- cmd;
- Git Bash discovered/not discovered;
- WSL distro parsing;
- custom profile validation;
- unavailable-default fallback.

### Git parsing

- clean repo;
- modified;
- untracked;
- staged;
- conflicts;
- ignored;
- renamed files;
- branch/upstream/ahead/behind;
- unusual/Unicode filenames;
- NUL-delimited porcelain parsing.

### Files/search

- tree creation;
- ignored items;
- rename propagation;
- file-index filtering;
- fuzzy ranking;
- long/Unicode paths.

### Diff

- unified parse;
- split mapping;
- additions/deletions/context;
- rename/binary states;
- edit eligibility.

## 30.2 Terminal integration tests — required

Against a real ConPTY on Windows:

- start shell;
- write input/read output;
- Unicode input/output;
- ANSI/VT color;
- resize;
- process exit;
- large output/scrollback;
- repeated create/destroy without handle leaks;
- title change propagation;
- cwd propagation where supported;
- Ctrl/key input correctness;
- clipboard/select/search smoke checks at the bridge layer;
- terminal process tree cleanup on pane close.

Shell matrix:

- Windows PowerShell 5.1 — mandatory;
- Command Prompt — mandatory;
- PowerShell 7 — test when installed, expected on dev machine;
- Git Bash — test when installed;
- WSL — test when WSL/distro installed;
- custom executable fixture.

## 30.3 Elevated-host tests — required

Automatable:

- IPC protocol validation;
- reject malformed/unauthorized request;
- clean broker shutdown;
- process/PTY lifecycle;
- denial/error handling.

Manual Windows smoke:

- UAC prompt;
- launch PowerShell 7 Admin;
- launch Windows PowerShell Admin;
- launch cmd Admin;
- launch Git Bash Admin if installed;
- visible admin indicator;
- UAC denial;
- elevated process kill/cleanup;
- relaunch does not unexpectedly prompt for UAC.

## 30.4 Git integration tests — required

Create temporary repositories and a local bare remote.

Test:

- init;
- detect status;
- stage;
- unstage;
- discard file;
- discard all with fixture confirmation path;
- commit staged;
- stage-all commit;
- amend;
- create branch;
- switch branch;
- default branch detection;
- publish branch to local bare remote;
- fetch;
- fast-forward pull;
- push;
- sync;
- ahead/behind;
- stash including untracked;
- pop stash;
- conflict state + mark resolved;
- recent commit history;
- diff current/staged/historical.

## 30.5 File/editor integration tests — required

- create file/folder;
- rename;
- move to Recycle Bin where test environment permits;
- watcher refresh;
- external clean-buffer modification reload;
- dirty-buffer external conflict protection;
- save;
- find/replace;
- line wrap state;
- rename open path propagation;
- large-file guardrails.

## 30.6 Persistence tests — required

- normal save/relaunch;
- interrupted/partial write simulation;
- corrupt primary + valid backup;
- corrupt both → safe fresh state;
- version migration;
- scrollback on/off;
- bounded history retention;
- missing project/shell after restore.

## 30.7 UI smoke tests — required

At minimum verify programmatically or with a repeatable automation harness:

- launch app;
- create project;
- create multiple sessions;
- switch projects;
- split panes;
- focus/resize/zoom/equalize;
- open Files/Git/Info;
- open file;
- open diff;
- use command palette;
- use branch flyout;
- open Settings;
- change theme/font/cursor;
- restore state on relaunch.

If full UI automation is impractical with current WinUI/Insider tooling, implement a deterministic smoke-test harness and document exactly which checks remain manual. Never claim unexecuted UI tests passed.

---

# 31. CI and verification strategy

## 31.1 Repository scripts

Provide one-command scripts:

```powershell
./scripts/Verify-Environment.ps1
./scripts/Build.ps1
./scripts/Test.ps1
```

`Build.ps1` should:

1. validate environment;
2. restore locked dependencies;
3. build native terminal bridge;
4. build WinUI app;
5. build tests;
6. optionally publish the Release x64 folder.

`Test.ps1` should:

1. run unit tests;
2. run integration tests permitted by environment;
3. clearly list skipped conditional shell tests;
4. return nonzero on failures.

## 31.2 GitHub Actions

Include a Windows CI workflow when technically compatible with the required toolchain.

Purpose:

- clean-machine restore/build;
- unit tests;
- noninteractive integration tests;
- artifact build verification.

Important limitation:

A public GitHub-hosted Windows runner may not match the exact Windows Insider OS build or Visual Studio Insiders environment. CI therefore supplements — not replaces — the required Insider-machine smoke verification.

## 31.3 Honesty rule

If the implementation environment cannot execute a Windows/WinUI binary directly, the final report must explicitly separate:

- checks actually executed;
- checks executed by CI;
- checks encoded but not executed;
- checks requiring user-side Insider machine execution.

No “all tests passed” claim without evidence.

---

# 32. Release-blocking reliability requirements

The v0.1 handoff is not acceptable if any of these are knowingly broken:

- app does not build from documented steps;
- terminal cannot reliably start/close/restart;
- terminal input is visibly corrupted;
- pane split/close can destroy unrelated pane state;
- project/session restoration loses common state;
- dirty editor buffers can be silently overwritten;
- destructive Git operations happen without intended confirmation;
- Git parser fails on spaces/Unicode filenames;
- admin pane can appear non-admin or vice versa;
- state corruption causes a crash loop;
- sidebar/tree/diff operations routinely freeze the UI;
- any visible shipping button is knowingly a no-op;
- mock/demo data is used instead of live project data.

---

# 33. Expected one-shot implementation deliverables

When this spec is approved and implementation is requested, the intended handoff should contain:

1. **WinKero v0.1 source tree**
2. **WinKero v0.1 Release x64 build folder/zip**, when the build environment can produce it
3. `README.md`
4. `BUILD.md`
5. `DEPENDENCIES.md`
6. `THIRD_PARTY_NOTICES.md`
7. `TEST-REPORT.md`
8. environment verification script
9. build script
10. test script
11. automated test projects
12. Windows CI workflow where viable

No installer/updater infrastructure.

---

# 34. Explicit DEFERRED list

These are legitimate future ideas but are **not part of WinKero v0.1**.

## 34.1 Integrated browser panes

Upstream Kero has native browser tabs/panes.

WinKero v0.1 does not.

The pane model should remain type-capable enough that a browser pane could be introduced later without rewriting project/session persistence.

## 34.2 Explorer shell integration

Potential future feature:

- Explorer context menu: `Open in WinKero`

Not required for v0.1.

## 34.3 Large external terminal theme catalog

Core supports proper theme selection and separate dark/light schemes.

Importing hundreds of Ghostty-style themes is not required for v0.1.

## 34.4 Special image/protocol parity

Do not spend v0.1 effort cloning every Ghostty/Alacritty-specific edge capability.

Use capabilities already provided by the pinned current Windows Terminal core when they come naturally; bespoke compatibility work is deferred.

---

# 35. Explicit NEVER list

These items are permanently removed from WinKero's roadmap for this project.

## 35.1 AI automation — NEVER

Do not implement:

- AI toggle;
- `+agent` / agent delegation;
- AI pane orchestration;
- agent setup UI;
- provider integrations;
- automation router.

Do not create architectural abstractions solely for future AI support.

## 35.2 Agent lifecycle/status — NEVER

Do not implement:

- Working/Blocked/Done badges;
- provider-reported agent status;
- agent attention navigation;
- agent completion notifications.

## 35.3 Updater/distribution infrastructure — NEVER

Do not implement:

- updater;
- release channel;
- automatic update checks;
- “Check for Updates” UI;
- Sparkle equivalent;
- installer/update service;
- store publishing pipeline;
- release-feed infrastructure.

A manually produced build zip is fine as a development handoff artifact and is not an updater/distribution system.

## 35.4 Localization — NEVER

English only.

Do not implement:

- language picker;
- translation files;
- locale selection;
- localization workflows.

Normal style/theme resource dictionaries are fine; do not add them solely for localization.

## 35.5 Alternative terminal backends — NEVER

There is one WinKero terminal implementation.

Do not implement:

- Ghostty backend;
- Alacritty backend;
- backend selector;
- plugin backend system;
- alternate renderer strategy solely for future swapping.

Internal interfaces may exist for testability, but not as a product-level multi-backend abstraction.

---

# 36. Canonical differences from macOS Kero

| Kero/macOS behavior | WinKero v0.1 |
|---|---|
| macOS traffic lights | Native Windows caption buttons |
| AppKit visual controls | WinUI 3 controls |
| Finder | Explorer |
| `Option as Alt/Meta` setting | Removed; not applicable to Windows |
| Ghostty/Alacritty backend picker | Removed permanently |
| `Thicken font strokes` macOS smoothing behavior | Windows-native font weight setting |
| macOS language picker | Removed permanently; English only |
| Sparkle updater | Removed permanently |
| AI settings/automation | Removed permanently |
| macOS shell defaults (`zsh`, etc.) | Windows shell profile system |
| single normal shell choice | PowerShell 5.1/7, cmd, Git Bash, WSL, custom + admin variants |
| Finder reveal actions | Explorer reveal actions |
| macOS Trash | Windows Recycle Bin |
| macOS shortcuts using Command | Windows-native chords designed not to steal terminal Ctrl sequences |
| AppKit popovers/menus | WinUI Flyout/MenuFlyout/ContentDialog |
| macOS appearance | Windows System/Light/Dark + Mica/Fluent styling |

---

# 37. Acceptance checklist

A reviewer should be able to answer **yes** to all of the following before WinKero v0.1 is considered complete.

## Application shell

- [ ] WinUI 3 app launches normally on target Windows Insider environment.
- [ ] Native title bar/caption/snap behavior works.
- [ ] Left and right sidebars resize/collapse/persist.
- [ ] Multiple windows work and restore separately.

## Projects/sessions

- [ ] Create/rename/close/reorder projects.
- [ ] Automatic and pinned project directories work.
- [ ] Create/rename/close/reorder sessions.
- [ ] Automatic terminal titles and manual override work.
- [ ] MRU Ctrl-Tab switcher works.

## Panes

- [ ] Horizontal/vertical nested splits work.
- [ ] Focus navigation works.
- [ ] Pointer resize works.
- [ ] Keyboard resize works.
- [ ] Equalize works.
- [ ] Zoom works.
- [ ] Closing one pane does not damage siblings.
- [ ] Layout restores after relaunch.

## Terminal

- [ ] Real embedded ConPTY terminal.
- [ ] Windows Terminal core renderer/components are integrated/pinned.
- [ ] Unicode/VT/color/resize/scrollback work.
- [ ] Selection/copy/paste/search work.
- [ ] PowerShell 5.1 works.
- [ ] PowerShell 7 works when installed.
- [ ] Command Prompt works.
- [ ] Git Bash works when installed.
- [ ] WSL works when installed.
- [ ] Custom shell profile works.
- [ ] Admin shell variants work with explicit UAC.
- [ ] Elevated pane is visually unmistakable.
- [ ] UAC denial is safe.

## Files/editor

- [ ] Project-rooted tree works.
- [ ] Git status appears in tree.
- [ ] File/folder create/rename/recycle actions work.
- [ ] Open/Open to Side work.
- [ ] Editor save/find/replace/wrap work.
- [ ] Syntax highlighting works for common formats.
- [ ] External clean-file reload works.
- [ ] Dirty files are never silently overwritten.

## Git/diff

- [ ] Clean/dirty/branch/ahead/behind state is correct.
- [ ] Stage/unstage/discard work.
- [ ] Conflict state/mark resolved works.
- [ ] Unified/split diff works.
- [ ] Live unstaged Edit mode works.
- [ ] Staged/historical diffs remain read-only.
- [ ] Commit variants work.
- [ ] Branch filter/switch/create works.
- [ ] Fetch/pull-ff-only/push/publish/sync work.
- [ ] Stash/pop works.
- [ ] Recent commits render correctly.
- [ ] Initialize Repository works.

## Info

- [ ] Current and project directory are correct.
- [ ] Explorer/VS Code/Copy quick actions work.
- [ ] Descendant process list works.
- [ ] CPU/memory/PID display works.
- [ ] Terminate/Force Kill work as permissions allow.
- [ ] Listening ports map to owning processes.
- [ ] Open localhost/copy URL/kill process work.

## Settings/persistence

- [ ] System/Light/Dark works.
- [ ] Toolbar Hide/Auto/Always works.
- [ ] Dark/light terminal themes work.
- [ ] Font family/size/weight work live.
- [ ] Sidebar font size works.
- [ ] Cursor Block/Bar/Underline works.
- [ ] Blink toggle works.
- [ ] Default/custom shell settings work.
- [ ] Restore history toggle works.
- [ ] Editor wrapping setting works.
- [ ] Reset to Defaults works safely.
- [ ] State writes are crash-resistant.

## NEVER audit

- [ ] No AI automation code/UI.
- [ ] No agent lifecycle/status code/UI.
- [ ] No updater code/UI.
- [ ] No localization UI/workflow.
- [ ] No alternative terminal backend picker/implementation.

## Quality

- [ ] No mock data in shipping views.
- [ ] No known no-op buttons.
- [ ] Automated tests pass where executed.
- [ ] Manual/CI/unexecuted checks are reported honestly.
- [ ] Source and binary build instructions are reproducible.
- [ ] Dependency versions and source commits are documented.

---

# 38. Final implementation directive

Once approved, build **WinKero v0.1** as a coherent Windows-native application.

The implementation priority is:

```text
Reliability
    → terminal correctness
    → project/session/pane persistence
    → Files/Git/Info correctness
    → editor/diff correctness
    → native WinUI polish
    → performance tuning
```

Do not trade correctness for a superficial “finished” appearance.

Do not ship inert buttons to make screenshots look complete.

Do not claim tests were run when they were not.

Do not revive NEVER features.

Do not treat WinKero as a mockup exercise.

**WinKero v0.1 should already be something a developer could plausibly keep open for a real working session.**
