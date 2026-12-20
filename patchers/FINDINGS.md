# NVIDIA Overlay RTX HDR slider unlock — findings (2026-12-12)

Live system: RTX 3080 Ti, driver 621.47, NVIDIA App 11.0.9.585,
Cyberpunk 2077 (D:\Games\Cyberpunk 2077). Full narrative: entry 18 in
`../PROGRESS.md` and `NVIDIA-OVERLAY-UNLOCKED.md` here. Re-runnable
automation: `overlay_unlock_patcher.py` (`--status` / `--dry-run` /
`--apply` / `--rollback`); raw evidence (logs, screenshots, staged and
backup copies) stays at
`D:\C\playpen\.troubleshooting\nvidia-overlay-unlock\`.

## Root causes (three stacked gates, no network gate found)

1. Windows HDR off on AOC primary -> native support `errorCode:16`
   (`HDR_DISABLED`), peak 0/0, `isAIHDRSupported=false`.
2. Slider template binding `disabled=ppeGameRelaunchInfo(filter)` in
   `osc\48.fdda62c272a49c62.js` — true while realtime
   `rtxHdrGameEnableState=false`.
3. DRS `game-filters` (0x00980896) Off on Cyberpunk profile -> Sets succeed
   but realtime never activates for RTX HDR or DVC.

## Fixes applied (all reversible)

- User enabled Windows HDR (AOC `HDREnabled=1`; support became 400-1100).
- JS v1 (`osc\main.61a92495293d6c3d.js`, `osc\48.fdda62c272a49c62.js`):
  force `isAIHDRSupported=true`, peak fallback 400/1600.
  Backup: `backup-20261212-030200\` (orig sha256 main
  `e337b0db…`, 48 `038fdf09…`).
- JS v2 (48 only): `ppeGameRelaunchInfo(t){return !1}`.
  Backup: `backup-v2-20261212-032754\`; patched sha256 `f0fa8745…`.
- `nvoc set "Cyberpunk 2077" game-filters 1` (game exited; DRS backup
  `%LOCALAPPDATA%\OpenNvidia\backups\20261212-034423-pre-write-Cyberpunk-2077`).
- Mouse fix: restart `NvContainerLocalSystem` service so Overlay respawns
  under SPUser (manual launches are click-through regardless of integrity).
  Game must relaunch after a service restart (hook breaks).

## Verified

- `TrueHdr Game support {enabled:true}`, `RtxDvc Game support {enabled:true}`
  (console.log.bak 03:45:37); live SetAIHDRState peak drags (CxNative
  03:46:41); user confirms HDR/DVC visibly apply in game.

## Rollback

1. Copy `backup-20261212-030200\*.js` over `osc\` files (or the v2 backup to
   undo only v2), then restart `NvContainerLocalSystem`.
2. `nvoc set "Cyberpunk 2077" game-filters 0` if needed.
NVIDIA App updates replace hashed chunk filenames — reapply per build.
Offline behaviour was not tested (user directed to ignore networking);
no offline gate was found in the examined JS/native paths. Assumed —
settle with a network-blocked run.
