# Design System Rules

## Ownership first

Every UI value encountered during the migration is classified before changing it.

### Microsoft-owned

Examples:

- native control min sizes and padding;
- focus visuals;
- pointer/pressed/disabled states;
- default corner radii;
- native control animations/transitions;
- MenuFlyout and ContentDialog behavior.

Action: inherit framework resources/templates. Prefer deleting WinKero overrides to copying Microsoft values.

### WinKero design-system-owned

Intentional application chrome or semantic product measurements.

Examples may include shell row geometry, pane chrome, app-specific icon roles, or stable spacing between WinKero-owned regions.

Action: centralize under `src/WinKero.App/DesignSystem/`. One-use values are allowed when they are intentional design decisions.

### Product-layout-owned

Workspace geometry such as initial sidebar widths, splitter geometry, pane constraints, or window dimensions.

These are still centralized because they are UI decisions, but they are not described as Microsoft control standards.

### User/content-owned

Examples: terminal font size, future Files text/icon size, editor font size.

Do not couple these to control density.

### Accidental hardcoding

Literal sizing or styling with no defensible semantic/product reason.

Action: replace with framework behavior or an existing semantic WinKero token.

## One-stop-shop rule

Intentional UI/design constants should not remain buried in control construction code solely because they are used once.

Prefer:

`problem -> design-system resource -> usages`

over:

`problem -> repository-wide search for the number`

Avoid pointless chains such as `A -> B -> C -> 4` unless each name represents a real distinct semantic.

## Naming

Name resources for purpose, not current numeric value.

Good:

- `WinKeroShellStatusRowHeight`
- `WinKeroShellSplitterWidth`
- `WinKeroPanelContentPadding`

Avoid:

- `WinKeroThirtyTwoPixelHeight`
- `SmallPadding2`

Microsoft-owned measurements should normally have no WinKero duplicate at all.

## Control policy

Keep native WinUI controls and their templates wherever possible.

Do not re-template a control merely to make it match another control numerically. SplitButton, DropDownButton, TabView, SelectorBar, NumberBox, MenuFlyout, ContentDialog, CommandBar, and AppBar each have their own framework semantics.

## Audit dimensions

The standards pass tracks:

- geometry;
- typography;
- spacing;
- iconography;
- corner radius;
- states;
- pointer behavior;
- keyboard behavior;
- focus visuals;
- ToolTips;
- animations/transitions;
- control choice;
- accessibility.

If WinUI already owns the correct behavior, the preferred migration is to remove WinKero code and let WinUI do it.

## Resource layout

- `DesignSystem/WinKeroDesignSystem.xaml` contains WinKero-owned product geometry and semantic styles for Default/Compact.
- `DesignSystem/LegacyV011.xaml` contains only compatibility overrides required to reproduce the stabilized v0.1.1 shell.
- `UiDensityController` adds Microsoft's `Compact.xaml` only for Compact, or `LegacyV011.xaml` only for Legacy. Default adds neither profile override.

Framework-owned styles are inherited rather than copied. System-control bridge styles use Microsoft public default-style keys where required (for example `DefaultButtonStyle`); WinUI controls such as `SplitButton` rely on the default style supplied by control metadata and intentionally omit `BasedOn`. Typography uses Microsoft styles such as `CaptionTextBlockStyle`, `BodyTextBlockStyle`, and `BodyStrongTextBlockStyle`.
## Native composition rules (Checkpoint 2)

Default/Compact UI follows a native-control-first decision tree: if WinUI provides the interaction, use that control and inherit its template, internal geometry, states, focus behavior, and animations. Product layout between controls uses the 4/8/12/16/24/36/48 epx composition scale documented in `native-winui-reference.md`.

Raw UI `FontSize` values are not the standard-mode typography system. Use Microsoft type-ramp resources (`CaptionTextBlockStyle`, `BodyTextBlockStyle`, `BodyStrongTextBlockStyle`, and larger roles where appropriate). Terminal/editor font settings remain content-owned and separate.

A centralized number is not automatically valid. Framework-owned measurements should be deleted, not renamed into WinKero tokens. WinKero tokens exist only for product-owned layout or compatibility values.
