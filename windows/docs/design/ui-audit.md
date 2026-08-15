# WinKero UI Standards Audit

Status values:

- `Legacy` — untouched stabilized implementation.
- `Infrastructure` — density plumbing exists; visual migration not performed.
- `Audit` — ownership/current behavior documented.
- `Migrated` — current Default/Compact behavior follows the agreed ownership rules.
- `Exception` — intentional deviation documented with rationale.

| Surface | Current owner guess | Status | First-pass direction |
| --- | --- | --- | --- |
| Legacy shell icon-button override | WinKero compatibility profile | Migrated | Isolated to `DesignSystem/LegacyV011.xaml`; Default/Compact use Microsoft `DefaultButtonStyle`. |
| App theme brushes | WinKero identity | Legacy | Preserve unless visual-design work explicitly changes them. |
| Main title bar | WinKero + Windows windowing | Audit | Product geometry centralized; interactive-title-bar/windowing behavior remains a separate pass. |
| Left project sidebar | mixed product layout/native ListView | Audit | Sidebar/product geometry centralized; ListView item/content migration remains later. |
| Session TabView strip | mixed shell/native TabView | Migrated | 38px shell row is centralized; TabView itself remains native. |
| New-session SplitButton | Microsoft WinUI control | Migrated | Default/Compact rely on the default style supplied by SplitButton metadata; no private/internal style key is referenced. v0.1.1 padding exists only in Legacy. |
| Status bar | WinKero shell + Microsoft controls/type ramp | Migrated | Shell row/padding centralized; Default/Compact use native Button and Caption typography; Legacy preserves 11px/24px overrides. |
| Right SelectorBar | Microsoft SelectorBar + WinKero host | Migrated | Default/Compact use Auto host row and no outer constraint; Legacy restores 42px row + 7,5 margin. |
| Settings | native controls + programmatic layout | Infrastructure | Density selector added; broader sizing migration later. |
| Files panel | mixed WinKero content/native controls | Legacy | Compact is a candidate for native controls; preserve lazy/materialized tree architecture. |
| Git panel | mixed WinKero content/native controls | Legacy | Audit small fonts/actions; prefer native sizing. |
| Info panel | mixed WinKero content/native controls | Legacy | Audit small action controls and typography. |
| Diff viewer | content-specific | Legacy | Separate content density from application chrome. |
| Editor viewer chrome | temporary/stabilized | Legacy | Do not use this branch to choose a replacement editor engine. |
| MenuFlyout | Microsoft | Legacy | Prefer native defaults; no WinKero compact imitation. |
| ContentDialog | Microsoft | Legacy | Prefer native defaults; no shell-size override. |
| Focus/pointer/keyboard states | mixed/unknown | Audit | Document first; remove custom behavior when native WinUI already owns it. |
| Animations/transitions | mixed/unknown | Audit | Document first; inherit native connected/state animations where applicable. |

## Hardcoded-literal review rule

`legacy-v0.1.1-hardcoded-ui-literals.txt` is an inventory, not an instruction to replace every number.

Each line must first be classified as Microsoft-owned, WinKero design-system-owned, product-layout-owned, user/content-owned, or accidental hardcoding.
## Checkpoint 2 native-composition pass

- Main window: dual title-bar strategy — Legacy custom row, native `TitleBar` for Default/Compact.
- Session strip: native `TabView.TabStripFooter` hosts the new-session `SplitButton`; standard row height is content-driven.
- Pane headers: standard-mode DropDownButtons use native sizing; pane bodies remain cached across chrome rebuilds.
- Right sidebar: `SelectorBar` navigates a `Frame` using directional `SlideNavigationTransitionInfo`; MainWindow owns panel instances so Files lazy/materialized state survives view changes.
- Files/Info/Git chrome: standard-mode typography maps to WinUI type-ramp styles and icon commands share one semantic command treatment.
- Git information architecture redesign remains deferred; this pass only normalizes the current control-centric surface.
