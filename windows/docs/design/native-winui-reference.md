# Native WinUI reference set

WinKero treats current Microsoft Windows/WinUI guidance and the WinUI 3 Gallery as normative implementation references for the Windows 11 standards migration.

## Primary Microsoft guidance

- Geometry: https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry
- Spacing/content basics: https://learn.microsoft.com/en-us/windows/apps/design/basics/content-basics
- Typography: https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography
- Title bar design: https://learn.microsoft.com/en-us/windows/apps/design/basics/titlebar-design
- TitleBar control: https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/title-bar
- TabView API: https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.tabview?view=windows-app-sdk-2.0
- TabView guidance: https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/tab-view
- SelectorBar API: https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.selectorbar?view=windows-app-sdk-2.0
- SelectorBar guidance: https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/selector-bar
- NavigationView guidance: https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/navigationview
- WinUI 3 Gallery: https://github.com/microsoft/WinUI-Gallery

## Rules derived from the references

### Native control first

Before composing an interaction from primitives, check whether WinUI already provides the control:

- app-integrated title area -> `TitleBar`
- document/session tabs -> `TabView`
- primary action plus adjacent menu -> `SplitButton`
- menu-opening button -> `DropDownButton`
- small fixed view switcher -> `SelectorBar`
- settings/top-level navigation -> `NavigationView`
- application command groups -> evaluate `CommandBar` / `AppBarButton`
- inline status -> `InfoBar`

If a native control fits, WinKero does not copy its template, internal padding, corner radius, state animations, focus behavior, or density metrics.

### Spacing

WinKero product composition uses the Microsoft/Fluent 4-epx rhythm:

| Token | epx | Intended use |
| --- | ---: | --- |
| `SpaceXs` | 4 | tightly related elements / compact product composition |
| `SpaceS` | 8 | control-to-control and label-to-control spacing |
| `SpaceM` | 12 | control/header/surface spacing |
| `SpaceL` | 16 | list/card padding and grouped composition |
| `SpaceXl` | 24 | content sections |
| `PageGutter` | 36 | page padding when the surface warrants it |
| `SectionWithTitle` | 48 | major section separation with title |

These are layout tokens, not replacements for native control padding.

### Typography

Default/Compact UI uses Microsoft type-ramp styles rather than raw UI font sizes:

- caption/metadata -> `CaptionTextBlockStyle`
- body -> `BodyTextBlockStyle`
- emphasized body/section label -> `BodyStrongTextBlockStyle`
- larger content -> `BodyLargeTextBlockStyle`
- subtitle -> `SubtitleTextBlockStyle`
- title -> `TitleTextBlockStyle`

Terminal/editor user font settings remain content settings and are not part of this rule.

### Geometry

Default/Compact do not invent per-control corner radii. Native controls inherit Microsoft geometry resources. Custom WinKero surfaces use the standard geometry vocabulary; arbitrary legacy values stay in `LegacyV011.xaml` only when compatibility requires them.

### Density

`Windows 11 — Compact` means only Microsoft's official `DensityStyles/Compact.xaml` resource dictionary. WinKero does not create alternate compact button, TabView, SelectorBar, or title-bar dimensions when Microsoft does not define them.

### Motion

SelectorBar page changes use a `Frame` and `SlideNavigationTransitionInfo`, sliding from the direction of navigation. Stateful panels such as Files are retained by the window and hosted by transient Frame pages so animation does not destroy their lazy/materialized state.
