# Checkpoint 2 — Native WinUI composition QA

Checkpoint 2 may span multiple commits. Each pass should leave a runnable, reviewable state. The checkpoint is complete only when Default reads as a normal contemporary WinUI 3 application and Legacy remains a usable compatibility mode.

| Surface | Checkpoint 2 expectation | Manual QA |
| --- | --- | --- |
| Title bar | Default/Compact use WinUI `TitleBar`; system caption buttons remain Windows-owned. Legacy retains the stabilized custom title row. | Switch Original <-> Default and verify title area changes live without restart; drag/maximize/minimize/close remain correct. |
| Shell icon commands | One semantic icon-button treatment based on native `SubtleButtonStyle`; no scattered 28/30px one-offs in standard modes. | Hamburger/pane toggle, Settings, New Window, right-sidebar toggle align visually and have consistent hit targets. |
| Command palette button | Native subtle text command with native typography. | Looks like a normal WinUI title-bar command, not a miniature legacy button. |
| TabView | Tab strip is content-driven; no 38px forced row in standard modes. `TabWidthMode="Compact"` remains only a tab-width behavior. | Tab height/icon/close spacing look native. |
| New-session SplitButton | Hosted in `TabView.TabStripFooter`; native SplitButton owns its template/padding/chevron in standard modes. | `+` primary action and dropdown are aligned with the tab strip and both actions still work. |
| Pane header | Standard modes use `Auto` height and native DropDownButtons; no 28x26 button sizing or 10/11px icon forcing. | Split and More controls look like actual DropDownButtons and pane content is not recreated. |
| SelectorBar | Native SelectorBar drives a `Frame`; left/right selection changes use directional slide transitions. | Info -> Files -> Git slides from right; reverse direction slides from left. |
| Files panel | Tree architecture unchanged. Header commands use standardized native command buttons. Tree text uses native type roles; Compact still gets Microsoft's TreeView density. | Expanded nodes survive switching away/back; no recursive re-enumeration behavior regression. |
| Info panel | Removes 9/10/11px micro-type in standard modes; native Buttons/DropDownButtons own their dimensions. | Session/directories/process/port hierarchy is readable at normal Windows scale. |
| Git panel | Current information architecture retained for now, but button-centric chrome and typography normalized. | No tiny 25/28px action buttons or 9px metadata in Default. Git redesign remains separate. |
| Status strip | Content-driven standard row, semantic Git colors for additions/deletions/clean/changed. | `+` is success-colored, deletion is critical-colored, changed is caution-colored, clean is success-colored. |
| Settings | Continues using native NavigationView. Standard-mode page typography follows Microsoft styles. Legacy sidebar-font override is clearly compatibility-only. | Navigation, focus, settings persistence, density Save behavior remain correct. |
| Spacing | New product-owned composition uses the 4/8/12/16/24/36/48 scale. | No obvious 3/5/7/10px layout rhythm is introduced outside Legacy/native control internals. |
| Original | Legacy compatibility resources and legacy title row remain available. | Original remains recognizably v0.1.1 and settings persist. |
| Default | Native controls/resources are authoritative wherever possible. | This is the primary acceptance screenshot: it should look like a WinUI 3 app before comparing Compact. |
| Compact | Default plus Microsoft's official Compact dictionary only. | Tree/list/text-input controls compact only where Microsoft defines overrides; no fake shrinking elsewhere. |
## Frame navigation safety

The first Pass 2 implementation navigated code-only Page subclasses and passed a managed wrapper containing a live `FrameworkElement` through `Frame.Navigate(Type, object)`. On the Windows/.NET 11 preview target, startup terminated inside the Frame navigation ABI before `MainWindow` finished construction.

The corrected contract is:

- use one XAML-backed `RightPanelHostPage`;
- defer the first right-panel navigation until `MainRoot.Loaded`;
- pass only an opaque string token through the Frame navigation parameter;
- keep cached Info/Files/Git controls in `RightPanelNavigationRegistry`;
- detach cached controls before reparenting them into a newly navigated host page;
- startup smoke must confirm a real top-level window handle, not merely a surviving process.
