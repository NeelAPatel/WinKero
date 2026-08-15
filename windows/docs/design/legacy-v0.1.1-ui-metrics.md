# Legacy UI Baseline — v0.1.1 Stabilized

This document anchors the **Original (v0.1.1)** compatibility profile.

## Exact baseline

- Git baseline: `08836b6` (`Disabled editing and stabilished read-only mode for all files. syntax is not fixed`)
- Branch at archival time: `dev`
- Archive: `WinKero archival v0.1.1-stabilized 2026-08-15_01-16-26.zip`
- Archive SHA-256: `034c6d9cd7ee73cda00ae8fe062c21ee70286559cf04f967faf36bc6d85186bf`
- Windows App SDK pinned at baseline: `2.4.0`

The Git commit plus archival ZIP are the byte-level reconstruction source. This document is the human navigation index; `legacy-v0.1.1-hardcoded-ui-literals.txt` freezes the literal-level UI scan before migration.

## App-level legacy resources

`src/WinKero.App/App.xaml`:

| Resource | Legacy value |
| --- | --- |
| `CompactIconButtonStyle.MinWidth` | 30 |
| `CompactIconButtonStyle.MinHeight` | 30 |
| `CompactIconButtonStyle.Padding` | 7,4 |
| `CompactIconButtonStyle.CornerRadius` | 5 |
| `SidebarHeaderStyle.FontSize` | 12 |
| `QuietCaptionStyle.FontSize` | 11 |

These names predate the Microsoft-backed density system. `CompactIconButtonStyle` does **not** mean Microsoft's official Compact density.

## Main shell legacy geometry

`src/WinKero.App/MainWindow.xaml`:

| Surface | Legacy value |
| --- | --- |
| title row | 40 |
| title padding | 8,0,148,0 |
| left sidebar initial width | 200 |
| left splitter | 4 |
| right splitter | 4 |
| right sidebar initial width | 340 |
| workspace minimum center width | 360 |
| session strip row | 38 |
| status row | 32 |
| right SelectorBar row | 42 |
| right SelectorBar margin | 7,5 |
| left sidebar content padding | 8 |

Runtime sidebar constraints in `MainWindow.xaml.cs`:

| Surface | Legacy range |
| --- | --- |
| left sidebar | 160–360 |
| right sidebar | 280–520 |

## Main shell legacy typography/action examples

- App title: 13.
- title bar icons: mostly 12.
- Settings/New Window icons: 13.
- New Session SplitButton: padding 8,4; icon 11.
- status branch override: padding 4,1; minimum height 24; icon/text 11.
- status/path text: 11.

## Pane chrome

`PaneWorkspaceControl.cs` includes:

- pane header row 30;
- pane header padding 7,0,3,0;
- pane title 11;
- split action 28x26 minimum, padding 7,3,7,3, icon 10;
- more action 28x26 minimum, padding 7,3,7,3, icon 11;
- pane splitter thickness 5.

## Files panel examples

`FilesPanel.cs` includes:

- root padding 8,5,8,8;
- path 10;
- panel title 12;
- tree icon 12;
- filename 11;
- Git badge 10;
- small action buttons 28x28 minimum, padding 6,3,6,3.

The Files tree lifecycle/lazy-loading architecture is not part of this design migration.

## Other surfaces

Git, Info, Diff, editor/viewer chrome, Settings, dialogs, and dynamically constructed controls contain additional hard-coded values. Their exact baseline lines are captured in `legacy-v0.1.1-hardcoded-ui-literals.txt` and are audited incrementally rather than rewritten in this infrastructure checkpoint.
