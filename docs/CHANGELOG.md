# Changelog - Open NVIDIA App

Public milestone summary. The detailed session-by-session log stays local-only
in `PROGRESS.md` (gitignored); this file is the tracked public record.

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
