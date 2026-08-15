# WinKero UI Standards Audit

Status values:

- `Legacy` — untouched stabilized implementation.
- `Infrastructure` — density plumbing exists; visual migration not performed.
- `Audit` — ownership/current behavior documented.
- `Migrated` — current Default/Compact behavior follows the agreed ownership rules.
- `Exception` — intentional deviation documented with rationale.

| Surface | Current owner guess | Status | First-pass direction |
| --- | --- | --- | --- |
| App-level `CompactIconButtonStyle` | Legacy WinKero override | Audit | Rename/re-scope or remove usages; do not confuse with Microsoft Compact. |
| App theme brushes | WinKero identity | Legacy | Preserve unless visual-design work explicitly changes them. |
| Main title bar | WinKero + Windows windowing | Legacy | Separate title-bar pass; do not force into generic control density. |
| Left project sidebar | mixed product layout/native ListView | Legacy | Centralize product geometry; inherit native list behavior where practical. |
| Session TabView strip | mixed shell/native TabView | Legacy | Keep TabView native; shell owns container geometry. |
| New-session SplitButton | native control + legacy explicit padding | Legacy | Remove template-fighting values where framework behavior suffices. |
| Status bar | WinKero shell | Legacy | Centralize intentional shell metrics; audit 11px typography and button override. |
| Right SelectorBar | native SelectorBar + legacy container | Legacy | Keep native control; audit margin/row constraints before overriding resources. |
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
