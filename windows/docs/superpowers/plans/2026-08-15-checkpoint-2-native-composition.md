# Checkpoint 2 Native WinUI Composition Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make Windows 11 Default use native WinUI 3 controls, typography, geometry, and composition while preserving Original (v0.1.1) and applying only Microsoft's official Compact density overrides.

**Architecture:** Keep the existing WinKero workspace, terminal, Files lazy-tree, and persistence architecture. Replace or normalize only UI composition: native TitleBar, native TabView/SplitButton/DropDownButton geometry, SelectorBar+Frame navigation, Microsoft text styles, and product-owned 4-based spacing centralized in the design system/helper.

**Tech Stack:** WinUI 3 / Windows App SDK 2.4.0, .NET 11 preview, C#, XAML, PowerShell verification scripts.

## Global Constraints

- Original (v0.1.1) must retain the stabilized legacy measurements.
- Default must prefer native WinUI controls and native control-owned sizing.
- Compact is Microsoft's official Compact.xaml only; do not invent Compact dimensions.
- Do not rewrite Files lazy/materialized tree behavior, terminal/ConPTY, editor behavior, or shell discovery.
- Git information architecture redesign is deferred; normalize its controls/typography only.
- Product-owned spacing follows the documented 4/8/12/16/24/36/48 epx scale.
- Native control internal padding, corner radii, focus visuals, and interaction states stay Microsoft-owned.

---

### Task 1: Native design-system bridge
**Files:** Create `src/WinKero.App/DesignSystem/WinKeroUi.cs`; modify `WinKeroDesignSystem.xaml`, `LegacyV011.xaml`.
- [x] Add shared product spacing and pane-layout constants.
- [x] Add helpers for Microsoft typography roles and native command/dropdown styles.
- [x] Keep old control dimensions in Legacy only.
- [x] Remove standard-mode custom control dimensions where WinUI owns them.

### Task 2: Main shell composition
**Files:** Modify `MainWindow.xaml`, `MainWindow.xaml.cs`, `App.xaml.cs`.
- [x] Use WinUI `TitleBar` in Default/Compact; retain legacy title row only for Original.
- [x] Put New Session `SplitButton` in `TabView.TabStripFooter` and remove fixed standard tab-strip/status heights.
- [x] Use native command styles and Microsoft typography.
- [x] Apply semantic Git status colors from WinUI resources.
- [x] Switch title-bar composition live when a saved density mode is applied.

### Task 3: Right sidebar navigation
**Files:** Create `Panels/RightPanelFramePages.cs`; modify `MainWindow.xaml`, `MainWindow.xaml.cs`.
- [x] Host Info/Files/Git in a `Frame` driven by `SelectorBar`.
- [x] Use directional `SlideNavigationTransitionInfo` matching Microsoft guidance.
- [x] Cache the actual panel instances so Files materialized/lazy state is not rebuilt merely by switching views.

### Task 4: Native panel controls and typography
**Files:** Modify `PaneWorkspaceControl.cs`, `InfoPanel.cs`, `FilesPanel.cs`, `GitPanel.cs`.
- [x] Remove standard-mode tiny DropDownButton/Button dimensions and micro font sizes.
- [x] Use Microsoft caption/body/body-strong typography roles.
- [x] Use native DropDownButton/SplitButton/Button dimensions in Default/Compact.
- [x] Preserve old metrics when Original is active.
- [x] Leave Files tree behavior unchanged and Git redesign deferred.

### Task 5: Settings alignment
**Files:** Modify `SettingsWindow.cs`.
- [x] Keep existing native NavigationView structure.
- [x] Replace page typography and arbitrary spacing/radii with Microsoft styles and the project spacing scale.
- [x] Make the legacy sidebar-font override explicitly Legacy-only.

### Task 6: Documentation and regression guards
**Files:** Create `docs/design/native-winui-reference.md`, `docs/design/checkpoint-2-native-composition.md`; modify design docs and `scripts/Static-Audit.ps1`.
- [x] Record Microsoft Learn/WinUI Gallery references as authoritative UI inputs.
- [x] Record the Checkpoint 2 QA contract.
- [x] Add static guards for native TitleBar, TabStripFooter, SelectorBar+Frame transitions, and removal of known tiny per-instance dimensions.
- [ ] Verify `git diff --check`, Debug build, full test suite, startup smoke, then manual Original/Default/Compact QA on Windows.
### Task 3A: Frame startup recovery

- [x] Replace code-only navigation pages with XAML-backed `RightPanelHostPage`.
- [x] Pass a basic string token instead of a live `FrameworkElement` wrapper through `Frame.Navigate`.
- [x] Defer initial right-panel navigation until `MainRoot.Loaded`.
- [x] Strengthen startup smoke to require a real top-level window handle.
