# Changelog - Open NVIDIA App

Public milestone summary. The detailed session-by-session log stays local-only
in `PROGRESS.md` (gitignored); this file is the tracked public record.

## Unreleased

- Tray icon right-click menu now uses a custom themed WinForms renderer that
  follows the app's dark/light palette and switches live when the theme
  changes; also corrected the "Open NVIDIA App" menu label.
- Automatic Open NVIDIA App release checks now open a custom pinned update card
  bottom-right (stays until dismissed) with **Show changelog** (expands the
  window with a scrollable, formatted in-app changelog pulled from the GitHub
  release body), **Later**, and **Download update** (opens the release page).
  `UpdateChecker` now parses the release `body`; Options adds a **Changelog**
  button to reopen the update card while an update is available.
- Automatic NVIDIA driver update checks now show a custom themed pinned
  notification card bottom-right (topmost, stays until dismissed) with app
  icon, driver version/release metadata, and Release details / TechPowerUp
  mirror / Later / Download driver actions, replacing the auto-dismissing tray
  balloon.
- **RTX HDR**, **RTX Dynamic Vibrance**, and **Classic filters** cards on the
  profile detail pane are now collapsible expanders using the same arrow as
  the Options telemetry section; each section remembers its expanded/collapsed
  state across restarts in `gui-settings.json`. RTX HDR header puts title,
  info icon and Experimental on the left with Windows HDR/Reset right-aligned;
  Dynamic Vibrance header combines title, Enable checkbox, requirements info
  icon and right-aligned Reset, with Intensity/Saturation immediately below.
  The info icon/popup explains that Dynamic Vibrance requires an HDR-capable
  monitor and Windows HDR enabled, and has no effect otherwise. Classic
  filters header shows the title on the left and its enabled/disabled state
  right-aligned, with the gate description/buttons and Live filters panel
  collapsing below.
- **Drivers** tab gained a **Restart NVIDIA driver** section below **Latest
  driver**; its button carries a UAC shield and runs `nvidia-smi -r` elevated.
- **Options** gained a collapsed-by-default **Block NVIDIA driver telemetry
  via hosts** expander beneath the **NVIDIA App** card. Per-domain toggles
  manage a marked `0.0.0.0` block in the Windows hosts file: 25 core
  telemetry/analytics domains (including recent OpenTelemetry/metrics
  endpoints) and a separate default-off **GeForce Experience / NVIDIA App
  (required for them to run properly)** section of 11 app/service/account
  domains including `gfe.geforce.com` and `services.gfe.nvidia.com` (breaks
  NVIDIA sign-in and updates). Each section has a **Select
  all** checkbox; hovering a domain shows a per-domain tooltip description.
  Driver check domains (`gfe.nvidia.com`, `gfswl.geforce.com`,
  `gfwsl.geforce.com`) stay unchecked and disabled while automatic driver
  checks are enabled and are removed from the hosts block when detected.
  `ngx.download.nvidia.com` (DLSS/NGX updates) is not included. Clearing the
  block restores the original hosts content byte-for-byte. The expander
  auto-collapses when leaving the Options tab and is collapsed when returning.

## 0.4.0 - 2026-12-24

### Live filters stop + NVIDIA _nvtopps control

- **Disable Live filters** now clears the game's active live filter stack
  (`ResetEntireStack`, then closes the Ansel session with
  `leaveFiltersEnabled=false`) instead of leaving filters operating. Verified
  live in Cyberpunk 2077: active Auto Depth of Field stack went 1 → 0.
- **Enable NVIDIA _nvtopps plugin** now lives inside **Options > Features**
  directly after Claim NvCamera automatically, styled with an orange checkbox
  box/check, orange **(Required for RTX HDR)** text beside it, and an **(i)**
  button whose popup carries the full explanation (SSD-write workaround vs
  live RTX HDR / Dynamic Vibrance `-132`, Display Container restart/admin,
  enable live vs disable on next game launch). The separate _nvtopps card was
  removed; Startup now sits directly below Features and above Minimize & tray;
  NVIDIA App stays bottom.
- Turning Windows HDR on or selecting RTX HDR **Overlay** mode while
  `_nvtopps` is disabled shows a popup explaining the requirement and offers
  one-click Enable (or elevated restart when not admin). RTX HDR info popups
  now mention the requirement terse.
- Options layout locked in AGENTS.md rule 9 for future changes.
- Features now ends with an **Experimental** subheading and, below it, the
  renamed **RTX HDR options (2000-nit unlock proxy panel)** toggle (word
  "Experimental" removed from the option label).
- RTX HDR requirements popup and info tooltips now note that a non-HDR-capable
  monitor means RTX HDR has no effect - leave it off; the NVIDIA _nvtopps info
  popup includes the same note.

### Startup options

- Options > Startup gained persisted **No splash screen on startup** (skip
  the splash window) and **Start minimized** (stay hidden in the notification
  area until restored from the tray) toggles. The Start with Windows note is
  inline to the right of its checkbox.

### Claim NvCamera, Options order and NVIDIA App uninstall

- Restored the persisted **Claim NvCamera** option beside Preview in the
  shared Live filters header and added a matching toggle under **Options >
  Features**. When enabled, a join timeout while the official overlay owns
  `Ansel:NvCameraControl` stops `NVIDIA Overlay.exe` hosts and retries the
  join inside the respawn window; the failure hint also points to it.
  Live-verified on Cyberpunk 2077 (`Connected - IPC 7.9.0 - 18 filters
  available - 1 in stack`).
- Added an **NVIDIA App** Options card (kept at the bottom of the tab)
  showing the detected installed version and a confirmation-protected
  **Uninstall NVIDIA App** button that launches NVIDIA's registered
  uninstaller elevated; the display driver stays installed.
- App test suite at 52/52 (Claim persistence/binding, uninstaller registry
  name matching + `UninstallString` parsing + elevated start info).

### Review hardening

- CLI writes always create the verified pre-write DRS backup (`--no-backup`
  removed); hardened flag parser, `--version`/`--help`, and global `--elevate`
  handling; invalid numeric flags now error.
- DRS `ResetSetting`/`DeleteSetting` also refuse the base profile; DRS backups
  use unique timestamped folders, verify source before/after copy, and write
  the manifest atomically.
- Filter-store writes hold one exclusive log handle through backup/append/
  read-back, flush to disk, and roll back the appended bytes on failed read-back.
- NVAPI initialization is single-threaded; `gui-settings.json` writes are
  atomic with a `.bak` fallback and corrupt-file recovery.
- Tabs/profile/game switches and window exit confirm before discarding
  unsaved edits; failed live NVAPI applies are retried; game detection only
  queries candidate exe names and ignores windowless helper processes.
- Added Windows CI (build + tests on push/PR), `.editorconfig`, `*.dmp` ignore,
  process-handle cleanup, CLI option parser tests, and app-level tests for
  settings persistence and unsaved-change prompts (51/51); live-verified game
  detection and the unsaved-changes prompt on the secondary display.

### Drivers tab and custom overlay hotkey

- New **Drivers** tab: detects the GPU/installed driver via `nvidia-smi`,
  queries NVIDIA's public GFWSL `getDispDrvrByDevid` endpoint (the same one
  the reversed NvDriverUpdateCheck64.dll uses) anonymously for Game Ready or
  Studio drivers, compares versions, shows release date/WHQL and opens
  Download driver / Release details links.
- **NVCleanstall** link on the Drivers tab for a slim telemetry-free driver
  install without the NVIDIA App.
- Drivers tab **Check for NVIDIA driver updates automatically** toggle with
  selectable interval (1/3/6/12/24 h, default 6 h), persisted and throttled;
  automatic checks run on startup and the background timer and show a tray
  notification when a newer driver is found.
- Info-icon tooltip bullet lists now have blank-line spacing between items.
- GFWSL driver query minimized to required fields only (live-tested):
  `dIDa`, `osC`, `is6`, `iLp`, `dch`, `upCRD`; dropped OS build, language,
  private-model, GFE version, beta and installed-type fields.
- Options gained **Overlay hotkey**: click Change hotkey and press a
  modifier + key; persisted in `gui-settings.json` (`OverlayHotkey`), with
  conflict restore and Esc/deactivate cancel.

### Options tab, update check, Start with Windows

- New **Options** tab with feature toggles (Auto-select running game,
  Experimental RTX HDR options, Preview selected live filter).
- **Check for updates automatically**: anonymous GitHub Releases API check
  (`api.github.com/repos/rugabunda/open-nvidia-app/releases/latest`, public
  endpoint only, no account/token/telemetry) on a selectable interval (default
  3 hours; 1/3/6/12/24 h), run on startup and by a background timer; terse
  inline **Last checked**, manual **Check now** (ignores throttle), status line
  and an **Open release page** link.
- **Start with Windows**: per-user HKCU Run registration for `nvoc-gui.exe`
  (no elevation, quoted path, removable).
- **Minimize & tray** dropdown in Options lists the same three behaviors as
  the top-bar tray-cycle button: **1 Normal**, **2 Minimize to tray**,
  **3 Exit to tray** (green); both controls edit the shared persisted
  `TrayBehavior` setting. Existing settings migrate from the old order
  (`TrayBehaviorOrder` 1 → 2) so the user's chosen behavior is preserved.

### Live filters: armed state and clearer connect failures

- **Enable** now arms Live filters instead of failing when the game is not
  running: status reads "Waiting for game — armed", the button reads **Disable**,
  and the game-detection poll connects automatically once a game is detected.
- While a running game's NvCamera peer is still starting, retries back off and
  keep the armed/waiting state; game exit releases the MessageBus session but
  stays armed, and a restarted game reconnects automatically. **Disable** cancels.
- Game detection now skips exited/zombie process entries (their handles can
  linger under the game's name), so stale `Cyberpunk2077.exe` entries no longer
  count as a running game.
- Live filters connect errors distinguish a MessageBus join timeout (the
  official NVIDIA overlay may hold `Ansel:NvCameraControl` — close it and try
  again) from a post-join timeout (joined the bus, but the game's `NvCamera`
  peer did not answer — make sure the game is fully loaded and running).

## 0.3.0 - 2026-12-20

### Live RTX HDR and RTX Dynamic Vibrance

- Live RTX HDR on the Overlay path and live RTX Dynamic Vibrance now reach the
  running game through private NVAPI calls resolved from `nvapi64.dll`
  (`NvAPI_SYS_SetTrueHDRParams` V2 struct `0x3001C` with the game display's
  NVIDIA display id, and `NvAPI_Set_DeepDVC_Intensity`) — the same mechanism
  NvBackend uses for the NVIDIA App overlay sliders. No NVIDIA App process or
  backend is required.
- Display id resolution follows NvBackend: game window → monitor device name →
  `NvAPI_GetAssociatedNvidiaDisplayHandle` → `NvAPI_DISP_GetDisplayIdFromDisplayHandle`.
- Overlay-mode RTX HDR applies Peak brightness (400-2000 as requested), Middle
  grey (driver limit 10-100), Contrast and Saturation live to the running game;
  Dynamic Vibrance applies Enable, Intensity and Saturation. Values are also
  saved to DRS for the next launch. Status text reports live application, and
  live HDR turns off when leaving Overlay mode or Windows HDR is disabled.
- Requirement confirmed live: Windows HDR must be ON and the game's own in-game
  HDR must be OFF (SDR) for RTX HDR / Dynamic Vibrance to act.

### Experimental 2000-nit RTX HDR ceiling unlock

- Stock `truehdr_drtm` kernels in `nvAIHDRx.dll` / `nvwgf2umx.dll` hard-clamp
  highlights around 1000 nits (even with Peak set to 2000). The experimental
  option deploys the GPL-3.0 `RtxHdrUnlock` proxy into the game folder (first
  free of `dxgi.dll`, `winmm.dll`, `version.dll`, `winhttp.dll`; existing files
  are never overwritten) and removes it when unticked. System driver files are
  never modified; unknown kernels are rejected safely (`RtxHdrUnlock.log`).
- Persisted **Experimental** checkbox beside the RTX HDR title reveals the
  panel; it reports detected GPU / SM / driver via `nvidia-smi`, links
  **RtxHdrUnlock proxy** to the upstream project, shows steps and a hover info
  box. Unverified GPU architectures disable the toggle and point upstream.
- Bundled verified builds in `third_party/rtx-hdr-unlock/` (with GPL-3.0
  license, notices, sources and port notes): `RtxHdrUnlock-sm86.dll` (local
  SM 8.6 port, confirmed on RTX 3080 Ti / driver 621.47) and
  `RtxHdrUnlock-sm89.dll` (official upstream v0.0.2 Ada build, verified
  drivers 616.92-635.05). Live test confirmed Peak brightness above 1100 now
  brightens the image; game restart required after toggling. The 1100-nit
  live clamp was removed so values up to 2000 reach the kernel.

### Windows HDR toggle

- **Windows HDR** checkbox in the RTX HDR cards (main window and overlay)
  toggles HDR for the primary display via DisplayConfig, equivalent to
  Win + Alt + B (no elevation), shows current state and polls so external
  changes sync. Tooltip mentions the hotkey; RTX HDR `i` icon explains
  Windows HDR ON / in-game HDR OFF.

### In-game overlay and live filters

- **Overlay** sidebar hosts RTX HDR and Dynamic Vibrance cards; edits
  auto-apply ~600 ms after the last change, with a status footer and apply
  messages. Mode explanations moved into info icons with wrapped tooltips.
- **Preview** checkmark in Live filters: selecting a catalogue filter
  immediately enables it in the game at its last-used control values (cached
  per filter), replacing the previous preview filter; manual Add/Remove clear
  preview tracking. Preview no longer disables the catalogue combo mid-update,
  so keyboard Down/Up keeps stepping through filters without losing focus.
- Live filters reconnect automatically when Auto is on or the game was last
  left enabled, with per-game persistence.

### Tray, title bar and launch

- Circular app icon in the system tray (left click restores, right click
  Open / Exit). Minimize and Close go to the tray per the persisted 3-state
  toggle button: 1 minimize to tray only, 2 close to tray, 3 normal. Real exit
  is the tray menu's Exit (disconnects live sessions).
- Header alignment fixed; Theme selector moved into the caption stack.
- **Launch game** button in the detail header launches any selected game's
  executable found by scan or custom location; when `nvoc-gui` is elevated the
  launch goes through `explorer.exe` so the game starts unelevated.

### Tests and docs

- Test runner grew to **42** passed tests (Windows HDR bitfields, RtxHdrUnlock
  proxy deploy/remove/fallback/foreign-file protection, plus SM 8.6/8.9 build
  selection).
- README headline/tables call out the experimental 2000-nit RTX HDR ceiling
  unlock, bundled builds and compatibility matrix; THIRD_PARTY_NOTICES records
  the GPL-3.0 RtxHdrUnlock sources/binaries; wrapped structured info tooltips
  (900 ms delay) replace inline mode text.

## 0.2.0 - 2026-12-20

### Live NvCamera game filters (P1)

- Talk to the in-game `Ansel:NvCamera` peer directly over NVIDIA's local
  MessageBus (named pipe `\\.\pipe\NvMessageBusBroadcast`, `NvMessageBus.dll`
  v1 interface): the session joins as `Ansel:NvCameraControl`, negotiates the
  IPC version (7.9.0 on driver 621.47), opens the Mods-only session
  (`SetAnselEnabledRequest` → `kOkModsOnly`), reads the 18-filter catalogue
  and stack, and drives controls live.
- `nvoc-gui` Classic filters card gained a **Live filters** section:
  **Connect** / **Disconnect**, status line, filter catalogue combo +
  **Add filter** (SetFilter at the active filter count), and a live stack with
  per-filter **Reset** / **Remove** and every filter control rendered from
  `GetFilterInfo` metadata — sliders with UI↔raw conversion and 80 ms
  per-control debounce, boolean checkboxes, all writes serialized. Closing
  the window disconnects and releases the bus identity.
- Dependency-free AnselIpc proto2 codec (envelope, filter requests, control
  metadata decoding) and `NvCameraSession` async client in `OpenNvidia.Core`.
- CLI diagnostics: `nvoc live-probe`, `nvoc bus-probe`.
- Verified live against Cyberpunk 2077: session enable, 18 filters listed,
  `Details.fx` added at stack index 0 (status 1), `Vignette` Intensity moved
  raw 0.5 → 0.85 → 0.5 with read-back, real-time slider drags confirmed in
  the GUI.
- The official NVIDIA overlay host holds `Ansel:NvCameraControl` while it is
  running; close it (or stop the respawning overlay processes) before
  connecting. The GUI shows a hint when the join times out.

### Games tab: Auto-select the running game

- New **Auto** checkbox beside the Games header. While checked, a 1.5 s poll
  detects the running game among the visible Games rows (exe name and full
  path when readable), prefers the foreground window's process and otherwise
  the most recently started match, selects its profile and scrolls it into
  view. Hidden rows are skipped; when nothing is running the current
  selection stays.

### Offline classic-filter presets (Core groundwork)

- Catalog of the 18 Freestyle filters and their 73 controls (bounds, steps,
  defaults, aggregate types), with attribution to NvFilterStudio/FORMAT.md.
- Pure editor for the NVIDIA Overlay `FilterPresets_v1` IndexedDB document:
  slots, add/remove/reorder, slider snapping and UI↔raw mapping, booleans,
  default reset, unknown-field preservation.
- Guarded store I/O: directory-scoped read (both V8 string encodings) and
  overlay-closed append with exclusive-log probe, SHA-256-verified backup,
  MANIFEST/log sequencing and read-back verification.
- CLI: `nvoc filters list` and `nvoc filters show <exe-fragment>` (read-only).

### Fixed

- Adding a live filter now sends `SetFilterRequest` with `stackIdx` equal to
  the active filter count (0 for an empty stack) instead of `InsertFilter` at
  index 1, which the game rejected with status 7 (`kInvalidRequest`); stack
  loading also reads from index 0.

### Tests and docs

- Dependency-free test runner grew from 26 to **40** passed tests (preset
  layer, codecs, control metadata).
- Release workflow: GitHub releases use the matching changelog section as
  their notes and attach the app screenshots (`screenshots/`, now tracked).
- Screenshot: `screenshots/live-filters-and-auto.jpg` — Auto-selected
  Cyberpunk 2077 with the Live filters panel connected.

## 0.1.0 - 2026-12-20

### P0: offline filter control
- `nvoc` CLI: `status`, `discover`, `profiles`, `profile`, `get`, `set`, `hdr`,
  `dv`, `backup`, `reset`, `doctor`.
- NVAPI/DRS is the only write path: SHA-256-verified store backups before
  writes, fullscreen-game write guard, elevation preflight, runtime setting-ID
  discovery, RTX HDR and RTX Dynamic Vibrance settings.
- `nvoc-gui` WPF shell: Games / Profiles / Global tabs, dark/light theme,
  profile search, P0 rows apply/reload/reset, editable driver-settings table,
  curated default view, value labels, undo/revert, reload button and UAC shield.
- 26-case dependency-free Core test runner (`tests/OpenNvidia.Tests`).

### Classic filters research (P1 groundwork)
- Managed CRC-validated LevelDB/WAL reader for the NVIDIA settings store.
- Classic filters panel listing all 18 classic filters; live store-write
  experiments recorded locally (no product write path yet).

### Tooling, docs and repository
- `patchers/overlay_unlock_patcher.py` unlocks the official app's RTX HDR
  overlay sliders and NPI visibility of `0x00980896`; idempotent with rollback.
- Reports moved to `docs/`; attribution in `THIRD_PARTY_NOTICES.md`.
- `.gitignore` keeps local-only material out of git: `references/`, `versions/`,
  archives, build outputs, `screenshots/`, `TODO.md`, `PLAN.md`, `PROGRESS.md`,
  `opencode.json`.
