# WinKero v0.1 — Windows Insider manual smoke checklist

Run this checklist on the canonical target: **Windows 11 Insider build 28000+ x64**, with the toolchain accepted by `scripts/Verify-Environment.ps1`.

This checklist complements automated Core/Integration/Smoke tests. It deliberately focuses on behavior that requires a real WinUI desktop, interactive UAC, terminal input/rendering, Explorer, and installed shells.

## 0. Preflight

- [ ] `./scripts/Verify-Environment.ps1` passes.
- [ ] `./scripts/Static-Audit.ps1` passes.
- [ ] `./scripts/Build.ps1 -Configuration Release -Publish` succeeds.
- [ ] `./scripts/Test.ps1` exits 0 and clearly reports any optional shell skips.
- [ ] `dotnet run --project tests/WinKero.SmokeTests/WinKero.SmokeTests.csproj -c Release -- --published ./artifacts/publish/win-x64 --launch` passes from an interactive desktop session.
- [ ] Published folder contains `WinKero.exe`, `helpers/process/WinKero.ProcessHost.exe`, and `helpers/elevated/WinKero.ElevatedHost.exe`.

## 1. Native window / layout

- [ ] WinKero launches without a console window.
- [ ] Custom WinUI title bar drags normally.
- [ ] Minimize, maximize/restore, close, and Windows 11 Snap Layout hover work.
- [ ] Mica is present when supported; terminal surfaces remain opaque/stable.
- [ ] Resize window from small to large sizes; no clipped caption controls or unusable sidebars.
- [ ] Collapse/restore left sidebar and right sidebar.
- [ ] Drag both sidebar resize grips through their supported ranges.
- [ ] Close/relaunch and confirm sidebar visibility/width restores.

## 2. Projects

- [ ] Open a normal Git repository as a project.
- [ ] Open a non-Git folder as a project.
- [ ] Open a linked Git worktree where `.git` is a file.
- [ ] Rename a project and confirm manual title persists.
- [ ] Use Automatic Title and confirm derived title returns.
- [ ] Pin Project Directory to a different valid folder.
- [ ] Return to Automatic Project Directory.
- [ ] Move project up/down in the project rail.
- [ ] Close a project; unrelated projects/sessions remain alive.
- [ ] Delete/move an opened project folder externally and confirm WinKero exposes recovery/error state rather than crashing.

## 3. Sessions / tabs

- [ ] `+` creates a session using the configured default shell.
- [ ] `▾` shows detected shell groups with stable ordering and no duplicate generated entries.
- [ ] Create at least four sessions with different profiles.
- [ ] Switch tabs repeatedly; background terminal processes remain alive.
- [ ] Rename a tab, then `Use Automatic Title`.
- [ ] Exercise Close, Close Others, Close Tabs to the Right, Close Files, Close Diffs, Close All.
- [ ] Drag/reorder tabs; order persists after relaunch.
- [ ] `Ctrl+Tab` provides fast MRU switching between recently used sessions.

## 4. Shell matrix

### Mandatory

- [ ] Windows PowerShell 5.1 starts, accepts input, exits/restarts cleanly.
- [ ] Command Prompt starts, accepts input, exits/restarts cleanly.

### When installed

- [ ] PowerShell 7 starts and reports the expected executable/version.
- [ ] Git Bash starts interactively.
- [ ] Each installed WSL distribution appears under WSL and launches the selected distro.
- [ ] Default WSL profile follows the system default distribution.
- [ ] Visual Studio Developer PowerShell is detected for installed VS Insiders instance(s).
- [ ] Visual Studio Developer Command Prompt is detected for installed VS Insiders instance(s).

### Custom profile

- [ ] Add a custom shell with explicit executable and arguments.
- [ ] Add an environment override and verify it exists inside the shell but not in the parent WinKero process.
- [ ] Set custom starting directory and verify it wins over inherited cwd.
- [ ] Hide a detected profile; it disappears from creation menus but stays manageable in Settings.
- [ ] Reorder profiles; launcher order changes predictably.
- [ ] Set a profile as default; primary `+` uses it.
- [ ] Temporarily remove/rename the selected executable; profile becomes unavailable and startup falls back safely.

## 5. Administrator sessions

- [ ] Launch PowerShell 7 as Administrator (when installed); exactly one explicit UAC prompt appears.
- [ ] Launch Windows PowerShell 5.1 as Administrator.
- [ ] Launch Command Prompt as Administrator.
- [ ] Launch Git Bash as Administrator when installed.
- [ ] Elevated pane/tab displays a persistent shield/Admin label.
- [ ] Confirm the elevated child actually has an elevated token with an appropriate shell command.
- [ ] Deny UAC; no zombie pane/process remains and normal WinKero stays usable.
- [ ] Close an elevated pane; helper/process tree exits.
- [ ] Relaunch WinKero with previously persisted elevated-pane metadata; startup must **not** silently trigger UAC.
- [ ] Verify WSL entries are not misleadingly labeled Windows Administrator/root equivalents.

## 6. Terminal correctness

- [ ] Type fast text continuously while resizing; no dropped/corrupted characters.
- [ ] Unicode: paste/type accented Latin, CJK, emoji, and box-drawing characters.
- [ ] 24-bit ANSI color test renders gradients/colors correctly.
- [ ] Run a full-screen TUI (for example `git log`, `vim`, `htop` in WSL, or equivalent); keyboard/mouse behavior remains usable.
- [ ] Selection + copy works.
- [ ] Paste works and does not interfere with normal shell shortcuts.
- [ ] Terminal find works where exposed by the pinned control.
- [ ] Large output scrollback remains responsive.
- [ ] Resize/reflow repeatedly.
- [ ] Cursor Block, Bar, Underline and blink toggle update running normal terminals without restarting them.
- [ ] Change terminal palette/font size in Settings; running normal and elevated terminals update without process restart.
- [ ] Terminal-reported title updates automatic tab title.
- [ ] Shell cwd tracking updates Info/project context when reliable.

## 7. Pane layout / lifetime

- [ ] Split Right/Left/Up/Down.
- [ ] Split using Same Profile.
- [ ] Split using a different shell profile.
- [ ] Split using an Administrator variant and handle UAC.
- [ ] Create at least six nested panes mixing orientations.
- [ ] Drag pointer splitters; only the intended sibling ratio changes.
- [ ] `Alt+Arrow` moves focus directionally.
- [ ] `Alt+Shift+Arrow` resizes toward the chosen direction.
- [ ] Equalize Panes.
- [ ] Zoom focused pane; unzoom restores the exact prior tree/ratios.
- [ ] Close a nested pane; unrelated siblings and shell processes remain intact.
- [ ] Switch tabs/projects while long-running commands execute; processes continue.
- [ ] Relaunch and confirm pane tree, ratios, focus metadata, shell profiles, and cwd restore.
- [ ] Drag a session tab into the workspace split target and confirm the resulting layout/content is acceptable. Record whether shell-process continuity is preserved; if not, treat it as a known v0.1 limitation rather than silent data loss.

## 8. Cross-shell cwd inheritance

Start in a path containing spaces and Unicode, for example `C:\Code\Win Kero Ω`.

- [ ] PowerShell → cmd split inherits the same Windows directory.
- [ ] cmd → PowerShell split inherits the same directory.
- [ ] PowerShell → Git Bash maps to `/c/...` semantics correctly.
- [ ] PowerShell → WSL maps through WSL-aware conversion when valid.
- [ ] WSL → Windows shell translates only when a valid Windows path exists.
- [ ] Invalid/unmappable WSL cwd falls back to the selected profile’s own start directory rather than fabricating a path.
- [ ] `Files → cd Here` quotes spaces/apostrophes correctly for PowerShell, cmd, Git Bash, and WSL.

## 9. Files panel

- [ ] Files is rooted at Project Directory rather than arbitrary terminal cwd.
- [ ] Expand/collapse deep trees including dotfiles.
- [ ] Git modified/staged/untracked/conflicted/ignored states show redundant badge/text/icon information.
- [ ] External create/delete/rename refreshes after debounce without storms.
- [ ] Open text file.
- [ ] Open to Side.
- [ ] Open in Default App.
- [ ] Reveal in Explorer.
- [ ] Copy Path.
- [ ] New File / New Folder.
- [ ] Rename file/folder and confirm matching open paths update where supported.
- [ ] Move to Recycle Bin and verify item reaches Windows Recycle Bin.
- [ ] Junction/symlink tree does not recurse forever.
- [ ] Long/Unicode paths remain usable.

## 10. Editor

- [ ] Open/edit/save C#, XAML/XML, JSON, JS/TS, Python, PowerShell, shell, HTML/CSS, Markdown, YAML, TOML, SQL, plain text.
- [ ] Syntax coloring appears for supported formats and does not block typing.
- [ ] `Ctrl+F`, next match.
- [ ] `Ctrl+H`, replace-all.
- [ ] Wrap-lines setting changes running editors.
- [ ] Disable wrap and verify horizontal scrolling.
- [ ] Dirty indicator/state protects unsaved content during close flow where surfaced.
- [ ] Dirty standalone file pane: Close Pane prompts Save / Discard / Cancel; Cancel preserves the pane and buffer.
- [ ] Dirty file tab: tab X, context Close, Close Others, Close Tabs to the Right, Close Files, and Close All never discard silently.
- [ ] Dirty working-tree diff in Edit mode: switching back to Review prompts Save / Discard / Cancel.
- [ ] Dirty session inside a project: Close Project prompts before any session workspace is disposed.
- [ ] Dirty editor in any background tab/project: closing the WinKero window cancels the system close until Save / Discard / Cancel resolves.
- [ ] Choosing Save when an external-file conflict prevents the save leaves WinKero open and keeps the dirty buffer.
- [ ] Choosing Discard is explicit and closes without saving; choosing Cancel leaves all affected sessions/panes open.
- [ ] Modify a clean file externally; editor reloads safely.
- [ ] Modify a dirty file externally; current buffer is not overwritten and explicit Reload / Keep Mine choices appear.
- [ ] Delete an open file externally; buffer remains visible with missing-source warning.
- [ ] Open an oversized file and confirm large-file guardrail prevents UI lockup.

## 11. Git status / changes / diffs

Use filenames containing spaces, Unicode, and rename operations.

- [ ] Clean/dirty state is correct.
- [ ] Branch + upstream + ahead/behind state is correct.
- [ ] Conflicts, staged, unstaged groups are correct.
- [ ] Stage one file.
- [ ] Unstage one file.
- [ ] Discard tracked file with intended confirmation behavior.
- [ ] Discard untracked file sends it to Recycle Bin.
- [ ] Discard All prompts explicitly and does not touch ignored files.
- [ ] Working-tree diff opens.
- [ ] Staged diff opens read-only.
- [ ] Unified / Split modes work.
- [ ] Working-tree Review → Edit works and saves through normal dirty-buffer rules.
- [ ] Historical commit diff is read-only.
- [ ] Large diff scroll remains responsive.
- [ ] Binary diff shows explicit binary state rather than garbage.

## 12. Git commit / branches / remotes

- [ ] Commit Staged preserves staged scope.
- [ ] Primary commit action changes with status: staged → Commit Staged; unstaged-only → Stage All & Commit; conflicts/clean → disabled.
- [ ] `Ctrl+Enter` in the commit message invokes the same current primary commit action.
- [ ] Stage All & Commit.
- [ ] Amend Last Commit with and without a new message.
- [ ] Stage All & Amend.
- [ ] Branch switcher search focuses immediately.
- [ ] Current/default branch indicators are correct.
- [ ] Create branch.
- [ ] Switch branch.
- [ ] Fetch.
- [ ] Pull is fast-forward-only; divergent history is rejected and deferred to terminal.
- [ ] Push.
- [ ] Publish Branch.
- [ ] Sync Changes performs ff-only pull then push.
- [ ] Stash All includes untracked files.
- [ ] Pop Stash.
- [ ] Recent commits show subject/author/hash.
- [ ] Clicking a recent commit opens a commit-wide historical diff.
- [ ] Copy commit hash/message.
- [ ] Non-Git project offers Initialize Repository and only runs it after explicit click.
- [ ] WinKero never requests/stores Git credentials; configured Git credential manager handles authentication.

## 13. Info panel

- [ ] Focus terminal and verify title/PID/elevation state.
- [ ] Current Directory and Project Directory show separately when they differ.
- [ ] Automatic project directory shows AUTO semantics where applicable.
- [ ] Explorer opens project/current directory as intended.
- [ ] VS Code quick action appears/works when installed.
- [ ] Copy directory path.
- [ ] Start descendant processes; process list shows process name/PID/CPU/memory/path when available.
- [ ] Graceful Terminate.
- [ ] Explicit Force Kill.
- [ ] Start a localhost server; listening TCP port maps to correct descendant process.
- [ ] Open `http://localhost:<port>/`.
- [ ] Copy URL.
- [ ] Kill owning process.
- [ ] Switch away from Info and confirm expensive polling stops/does not consume noticeable CPU.

## 14. Command palette / keyboard

- [ ] `Ctrl+Shift+P` opens palette.
- [ ] Search/open project file.
- [ ] Switch open session.
- [ ] Create normal/admin shell session.
- [ ] Split each direction with chosen profile.
- [ ] Equalize / zoom pane.
- [ ] Switch Files/Git/Info.
- [ ] New Project / Settings entries work.
- [ ] Escape dismisses; Enter executes; arrow navigation works.
- [ ] Common terminal Ctrl sequences still reach the terminal rather than being stolen accidentally.

## 15. Settings

- [ ] System / Light / Dark works while app is running.
- [ ] System follows Windows appearance after relaunch.
- [ ] Toolbar Hide / Auto / Always Show.
- [ ] Separate dark/light terminal palettes.
- [ ] Font family accepts installed monospace family names and known suggestions.
- [ ] Font size 8–32 validation.
- [ ] Font weight changes native editor/diff/UI where supported; terminal wrapper limitations, if any, are documented rather than faked.
- [ ] Sidebar font size 9–18 visibly changes project rail density.
- [ ] Live preview follows theme/font/cursor choices.
- [ ] Default shell/profile manager flows all work.
- [ ] Restore session history warning/setting works.
- [ ] Reset to Defaults asks before erasing custom settings/profiles and does not delete project files.
- [ ] Confirm there are **no** Language, AI, Update, or terminal-backend settings.

## 16. Persistence / crash recovery

- [ ] Create multiple windows with different project lists/positions/sidebar states; relaunch restores them independently.
- [ ] Kill WinKero during/near state write; next launch recovers current or backup JSON without crash loop.
- [ ] Corrupt primary `settings.json`; backup/default recovery occurs.
- [ ] Corrupt primary `state.json`; backup/default recovery occurs.
- [ ] Corrupt both primary and backup; app starts with safe fresh state and remains usable.
- [ ] Enable history, produce output, relaunch: bounded static history appears above a clear Fresh Shell divider.
- [ ] Disable history: old output is not restored into new terminal sessions.
- [ ] Inspect `%LOCALAPPDATA%\WinKero\history`; growth remains bounded.
- [ ] Inspect `%LOCALAPPDATA%\WinKero\logs`; errors are diagnostic and old daily logs prune.
- [ ] Missing shell/project after restore does not crash startup.
- [ ] Close the last clean WinKero window, relaunch, and confirm its final project/tab/pane/window state was persisted before teardown.
- [ ] Close one window while another remains; relaunch and confirm only the surviving window is restored.

## 17. Performance soak

- [ ] Keep WinKero open for at least one normal development session.
- [ ] 10+ tabs / 10+ terminal panes across several projects remain responsive.
- [ ] Repeat create/close terminal panes 100 times; watch Handle count/Private Bytes for obvious unbounded growth.
- [ ] Stream large terminal output while using Files/Git/Info.
- [ ] Open a large diff and scroll rapidly.
- [ ] Trigger rapid filesystem changes (build output) and confirm watcher debounce avoids UI storms.
- [ ] Switch projects/tabs rapidly while Git refreshes; cancellation prevents stale data from replacing current UI.

## 18. NEVER audit

- [ ] No AI automation UI/code.
- [ ] No agent lifecycle/status UI/code.
- [ ] No updater/check-for-updates/release-channel code.
- [ ] No language picker/localization workflow.
- [ ] No Ghostty/Alacritty/alternate terminal backend selector.
- [ ] No web/xterm.js terminal surface.

## Sign-off record

Record:

- Windows build:
- Visual Studio Insiders build:
- .NET SDK:
- Windows SDK:
- Git version:
- Optional shells installed:
- Commit SHA tested:
- Release folder SHA-256/ZIP SHA-256:
- Automated test summary:
- Manual failures/notes:
- Reviewer/date:
