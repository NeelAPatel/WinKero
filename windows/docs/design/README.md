# WinKero UI Design System

This directory is the traceable home for WinKero UI and design decisions.

## Source of truth

- Microsoft-owned control behavior, sizing, templates, interactions, focus visuals, and animations are inherited from the Windows App SDK whenever possible.
- WinKero-owned UI decisions are centralized under `src/WinKero.App/DesignSystem/` as they are migrated.
- Intentional WinKero UI constants belong in the design system even when currently used once. Avoid alias chains that do not add semantic meaning.
- Product layout, content sizing, and framework control density remain separate concepts.

## Density profiles

See [density.md](density.md).

- **Original (v0.1.1)** — compatibility profile for the stabilized pre-design-system UI; existing pre-feature settings migrate here.
- **Windows 11 — Default** — Microsoft default control sizing from the Windows App SDK version WinKero currently targets.
- **Windows 11 — Compact** — Microsoft's official Compact resources where WinUI defines them; otherwise Microsoft Default.

There is no WinKero "imitate Compact" mode. If WinKero later needs a shell-specific dense metric, it must be documented as WinKero-owned rather than presented as a Microsoft standard.

## Migration records

- [design-system.md](design-system.md) — ownership and naming rules.
- [legacy-v0.1.1-ui-metrics.md](legacy-v0.1.1-ui-metrics.md) — frozen compatibility baseline.
- `legacy-v0.1.1-hardcoded-ui-literals.txt` — generated literal-level snapshot from the stabilized source before migration.
- [ui-audit.md](ui-audit.md) — running standards audit and migration status.
- [native-winui-reference.md](native-winui-reference.md) — normative Microsoft/WinUI references and the native-control decision rules.
- [checkpoint-2-native-composition.md](checkpoint-2-native-composition.md) — Checkpoint 2 acceptance/QA table.

## Branch scope

`feat/ui-w11-standards` proceeds in three stages:

1. **Infrastructure** — density setting, persistence, official resource switching, design-system structure, legacy archive.
2. **Audit/migration** — classify existing literals and migrate framework-owned or accidental custom sizing.
3. **Native behavior cleanup** — remove custom interactions/animations/focus behavior where WinUI already owns the correct behavior.

Out of scope unless a UI migration requires a minimal call-site change:

- Files lazy-loading/materialization architecture.
- shell discovery/startup architecture.
- editor engine architecture.
- terminal engine/ConPTY architecture.
