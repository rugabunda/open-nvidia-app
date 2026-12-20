# Changelog — Open NVIDIA App

Public milestone summary. The detailed session-by-session log stays local-only
in `PROGRESS.md` (gitignored); this file is the tracked public record.

## 0.1.0 — 2026-12-20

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
