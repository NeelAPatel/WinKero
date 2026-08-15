# UI Density

## Contract

WinKero stores one durable setting: `UiDensityMode`.

| Stored value | User-facing label | Behavior |
| --- | --- | --- |
| `Legacy` | Original (v0.1.1) | Compatibility baseline for the stabilized pre-migration UI. |
| `Default` | Windows 11 — Default | Do not apply Compact overrides. Native WinUI controls inherit the active Windows App SDK defaults. |
| `Compact` | Windows 11 — Compact | Apply Microsoft's official `DensityStyles/Compact.xaml` resource dictionary. Controls not overridden by Microsoft remain on Default resources. |

Fresh/default settings use `Default`.

Settings created before this feature intentionally migrate to `Legacy` because their serialized schema has no density field; installing the infrastructure must not silently redesign an existing WinKero installation.

If a persisted enum value is present but invalid, validation also falls back to `Default`. This is different from a missing pre-v2 value, which intentionally migrates to `Legacy`.

## Microsoft ownership

Do not copy Microsoft's Default or Compact measurements into WinKero resources merely to freeze them.

The active Windows App SDK is authoritative. Updating the SDK is expected to allow framework-owned controls to inherit Microsoft's updated behavior.

The official Compact dictionary is:

`ms-appx:///Microsoft.UI.Xaml/DensityStyles/Compact.xaml`

The dictionary is applied after the control resources in the effective visual resource chain, as required by Microsoft documentation.

## Runtime switching

The Settings > Interface page stages a density selection locally.

- Selecting an option does not change the UI.
- **Save** persists the enum.
- After persistence succeeds, the density resource is applied to the Settings visual root and all open WinKero main windows.
- Compact -> Default/Legacy removes the Compact dictionary.
- Legacy adds `DesignSystem/LegacyV011.xaml` at the visual root; Default/Compact use the base design-system dictionary merged after `XamlControlsResources`.
- A restart is not the normal contract. A control that truly cannot refresh safely is an explicit exception and must be documented in `ui-audit.md`.

## Scope rules

Density is not the same as:

- terminal font size;
- editor font size;
- Files tree text/icon sizing;
- sidebar widths;
- pane ratios;
- title-bar/window geometry.

Those are separate user-content or WinKero product-layout concerns.

## No imitation layer

WinKero does not invent Compact values for controls that Microsoft leaves unchanged.

If a WinKero-owned shell surface later needs a dense value for cohesion, that value is a WinKero design-system decision and must be named/documented as such.
