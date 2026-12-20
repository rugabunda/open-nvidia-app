# Nvidia Overlay Unlocked — how the RTX HDR / Dynamic Vibrance sliders were unlocked

**Date:** 2026-12-12 · **Machine:** RTX 3080 Ti, driver 621.47, NVIDIA App
11.0.9.585 (`C:\Program Files\NVIDIA Corporation\NVIDIA App`), Cyberpunk 2077
(`D:\Games\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe`) · **Short record:**
`FINDINGS.md` (this folder); project log entry 18 in `../PROGRESS.md`;
re-runnable automation: `overlay_unlock_patcher.py` here (self-test:
`test_patcher.py`). Raw evidence (logs, screenshots, staged/backup copies)
stays at `D:\C\playpen\.troubleshooting\nvidia-overlay-unlock\`.

## Summary

The Alt+F3 filters menu showed RTX HDR with greyed, immovable sliders. It
looked like an "offline lock", but live logs showed three stacked local gates
instead — no network check was found in any examined code path:

1. **Windows HDR off** on the Cyberpunk display (AOC Q27G3XMN, primary):
   native support returned `errorCode:16` (`HDR_DISABLED`), peak range 0/0,
   `isAIHDRSupported=false`.
2. **Slider disable binding:** the Angular template binds
   `disabled=ppeGameRelaunchInfo(filter)` on every `igo-filter-slider`
   (`osc\48.fdda62c272a49c62.js`). For TrueHDR that function returns true
   while realtime `rtxHdrGameEnableState=false` — always the case at the main
   menu and on the overlay path exercised here.
3. **DRS `game-filters` Off:** Cyberpunk's profile had
   `0x00980896 = 0`. Native Set calls succeeded and preview screenshots
   completed, but realtime state stayed `enabled:false` for both RTX HDR and
   RTX Dynamic Vibrance, so nothing applied in the game.

Fixes, in the order they mattered: enable Windows HDR; patch the two JS gates
(v1 support/peak fallback, v2 `ppeGameRelaunchInfo`); respawn the Overlay
through its container service (manual launches are mouse click-through);
set DRS `game-filters=On` and relaunch the game.

## Evidence trail (what the logs actually said)

Overlay console log:
`%LOCALAPPDATA%\NVIDIA Corporation\NVIDIA Overlay\console.log`

Before the fix (HDR off, e.g. 03:04):

```
FilterSection  RtxHdr system support per display {
  "isSupported": false, "errorCode": 16,
  "minPeakBrightness": 0, "maxPeakBrightness": 0 }
PpeService  ErrorList: [...,{"errorId":4,"hardConstraint":false,"valueSet":true},...]
FilterSection  TrueHdr state received {
  "supported": false, "supportError": 16, "enabled": true,
  "peakBrightness": 0, "middleGrey": 100, "contrast": 25, "saturation": 0 }
FilterSection  TrueHdr Game support { "enabled": false, "errorCode": 0 }
```

`errorCode 16` is bit 4. In `osc\main.61a92495293d6c3d.js` the enum
`AihdrUnSupportedErrors` maps bit 4 to `HDR_DISABLED=4` (soft constraint:
`hardConstraint:false`). PpeService's `getErrorCodeList(16)` therefore sets
`isAIHDRSupported=!1`; FilterSection then constructs the PPE filter instance
with disabled flag `!ppeService.isAIHDRSupported`, and
`constructTrueHdrFilterControls` receives min=max=0, so the Peak slider is
dropped (only Middle greys / Contrast / Saturation render).

On the "offline" hypothesis: the only online check in the overlay JS,
`NvCameraService.isFeatureAvailable()` in `osc\main.*.js`, defaults to
`{gameFilterSupport:true, photoModeSupport:true}` when offline. DVC's
`offlineSupported:false` field (native `GetAIDVCState` response) is never
read by any JS in `osc\` or `www\`. A network-blocked run was **not** done
(user directed: ignore networking/firewall, Cyberpunk blocked for testing) —
offline behaviour is therefore *assumed* from code paths, not proven.

## Step 1 — Enable Windows HDR on the Cyberpunk display

Settings → Display → AOC Q27G3XMN → Use HDR = On (user action).
Registry confirmation:
`HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\MonitorDataStore\AOCB3261APS2JA000468_09_07EA_EE`
`HDREnabled` 0 → 1. Cyberpunk's own setting was already correct for RTX HDR
(`%LOCALAPPDATA%\CD Projekt Red\Cyberpunk 2077\UserSettings.json`:
`HDRModes=None`, `HDR10PlusGaming=false` — in-game HDR must be off).

After this, native support flipped (03:11:22, and again in the final
container session):

```
RtxHdr system support per display {
  "isSupported": true, "errorCode": 0,
  "minPeakBrightness": 400, "maxPeakBrightness": 1100 }
```

## Step 2 — JS patch v1: force support + sane peak range

Files (NVIDIA App 11.0.9.585 hashed chunk names):
`C:\Program Files\NVIDIA Corporation\NVIDIA App\osc\48.fdda62c272a49c62.js`,
`...\osc\main.61a92495293d6c3d.js`. Script:
`nvidia-overlay-unlock\patch.py` (byte-exact replacements, each asserted to
occur exactly once before any write; `node --check` clean on both outputs).

| File | Replacement |
|---|---|
| 48 | `this.ppeService.isAIHDRSupported=r.isSupported` → `this.ppeService.isAIHDRSupported=!0` |
| 48 | `this.trueHDRPeakBrightnessMin=r.minPeakBrightness` → `…=r.minPeakBrightness\|\|400` |
| 48 | `this.trueHDRPeakBrightnessMax=r.maxPeakBrightness` → `…=r.maxPeakBrightness\|\|1600` |
| 48 | `this.ppeService.maxPeakBrightness=r.maxPeakBrightness` → `…\|\|1600` |
| 48 | `this.ppeService.minPeakBrightness=r.minPeakBrightness` → `…\|\|400` |
| main | `this.isAIHDRSupported=se.isSupported` → `this.isAIHDRSupported=!0` |
| main | `this.maxPeakBrightness=se.maxPeakBrightness` → `…\|\|1600` |
| main | `this.minPeakBrightness=se.minPeakBrightness` → `…\|\|400` |
| main | `this.isAIHDRSupported=!1,this.constructErrorItem` → `…=!0,…` |
| main | `this.isAIHDRSupported=ae.globalSupport` → `this.isAIHDRSupported=!0` |

Originals backed up to `nvidia-overlay-unlock\backup-20261212-030200\`
(main sha256 `e337b0db…` 7,043,228 B; 48 sha256 `038fdf09…` 170,947 B).
Patched: main `834c9267…`, 48 `1de0f16b…`. Deployed by killing the Overlay
tree, copying staged files over `osc\`, and relaunching.

## Step 3 — JS patch v2: neutralize the slider disable binding

The template gate is `ppeGameRelaunchInfo` (48 chunk). Script
`patch2.py` regex-replaces the whole method (asserted single substitution,
v1 markers re-asserted present):

```
ppeGameRelaunchInfo(t){return !1}disablePeakBrightnessSlider
```

Backup: `backup-v2-20261212-032754\`; patched 48 sha256 `f0fa8745…`
(170,455 B), `node --check` clean. This also hides the "Relaunch game to see
effects" note, which is how the patch was confirmed live while realtime was
still false. Note: attempting to rename `CefCache` aside was denied (files
locked) and the cache was **not** cleared — CEF revalidated the
changed-size chunk from disk anyway.

## Step 4 — Mouse fix: the Overlay must be container-spawned

Symptom after Steps 2–3: panels render and hotkeys work, but the mouse
passes behind the panel (click-through) — in menu and in-game. Diagnosis:

- Manually launched Overlays (elevated shell: integrity High; then medium
  via a duplicated Explorer token, verified RID 8192) both failed the same
  way. The container-spawned Overlay is also medium (RID 8192), so integrity
  was **not** the differentiator — registration/parentage is: mouse capture
  is set up with the game hook by the SPUser container plugin host that
  normally spawns the Overlay.
- Killing the manual Overlay does not respawn it (physical Ctrl+Z no-ops).
- Fix: restart the container service and let it respawn the Overlay:

```powershell
sc.exe stop  NvContainerLocalSystem
sc.exe start NvContainerLocalSystem
```

Result: Overlay main PID 30444 with parent 40520 (new SPUser container),
mouse working everywhere again. Side effect, learned the hard way:
restarting the service breaks the hook in an already-running game — the
game must be relaunched after a service restart.

## Step 5 — DRS `game-filters=On` (the actual realtime gate)

With HDR on and JS patched, sliders moved but HDR/DVC still did not change
the game: Sets finished ("TrueHDR filter values updated and are being
applied", `applyEffectInRealTime:true`, no failures), yet
`TrueHdr Game support` / `RtxDvc Game support` stayed `enabled:false`.
Classic Freestyle filters worked (NvCamera hook healthy; preview shots
completed), Cyberpunk was medium-integrity with `nvspcap64.dll` +
`NvCamera64.dll` loaded, and `DlssOnGameLaunched` registered — ruling out
permissions/hook-attach. The remaining difference: profile row
`0x00980896` ("Toggle to Enable/Disable Game Filters", driver-named by
`nvoc settings --all`) was explicitly Off.

With Cyberpunk fully exited (nvoc's write guard requires this):

```powershell
& 'D:\C\playpen\.games\open-nvidia-app\src\OpenNvidia.Cli\bin\Release\net10.0-windows\nvoc.exe' `
  set 'Cyberpunk 2077' game-filters 1
# Backup: %LOCALAPPDATA%\OpenNvidia\backups\20261212-034423-pre-write-Cyberpunk-2077 (SHA-256 verified)
# Wrote 1 row(s): game-filters=0x00000001 (On) — Read-back verified.
```

## Verification (final state)

- `TrueHdr Game support {enabled:true, errorCode:0}` and
  `RtxDvc Game support {enabled:true}` — console.log.bak, 03:45:37
  (previously always `enabled:false`).
- Live drags applied in-game: `SetAIHDRState params = … 23280 1 934…1100 …`
  (CxNative log, 03:46:41), `SetAIDVCState` likewise; DRS saves persist on
  menu close (peak 1100, saturation 100 [= UI 0 + offset], middle grey 100,
  contrast 125; DVC intensity currently 0 per the user's own drag).
- User confirms: all filters addable, all sliders move, classic filters
  work, and RTX HDR / Dynamic Vibrance visibly change the game.

## Rollback

1. Copy the backup JS files back over `osc\` and restart
   `NvContainerLocalSystem` (relaunch the game after).
2. `nvoc set "Cyberpunk 2077" game-filters 0` if the DRS toggle should revert
   (the pre-write backup above also restores the whole store).
3. Windows HDR can be left on — it is required for native RTX HDR support.

## Caveats / persistence

- NVIDIA App updates replace the hashed chunk filenames
  (`48.fdda…`, `main.61a9…` are 11.0.9.585 names); patches must be
  reapplied per build, or an app repair/update will silently restore them.
- With Windows HDR off, v1's fallback (400/1600) makes sliders move, but
  native realtime/visual HDR still requires HDR on — the patch unlocks the
  UI, not physics.
- Reboot persistence assumed (container respawn is the normal boot/session
  path); settle by rebooting and pressing Alt+F3 once.

## Follow-up test: SDR vs HDR, and driver path (2026-12-12 later)

- **Windows HDR off (SDR):** the v1 fallback lets the Peak slider travel to
  1600 nits, but it is UI-only — native support is `HDR_DISABLED`, realtime
  never activates, nothing changes in the game, and values do not stick on
  reopen (controls are rebuilt from native state, which reports peak 0).
- **Windows HDR on:** native `GetAIHDRDisplayInfoForProcess` supplies the
  real range for the AOC — min 400, max **1100** nits (the display's HDR
  metadata limit shown in display settings). The slider is capped there
  because the fallback `||1600` only applies when the native value is 0.
- **Driver path:** the Cyberpunk profile was then flipped to
  `hdr.driver-flags (0x00432F84) = 0x06` (Enabled via driver). With HDR on,
  game-filters On, and the game relaunched, realtime stayed
  `enabled:true` (04:32:55) — working, capped at the display's 1100 nits.
  On the driver path the four overlay tone rows are ignored by design
  (see project README "RTX HDR: two different paths").
- **In-game HDR must be off:** if Cyberpunk's own HDR mode is enabled, RTX
  HDR stops working (realtime error `GAME_HDR_ENABLED`). Working
  combination: Windows HDR **on**, in-game HDR **off**
  (`HDRModes=None` in UserSettings.json) — matching the overlay's own note
  ("Enable HDR, disable Auto-HDR from Windows display settings and disable
  in-game HDR to use this feature").

## Artifacts (evidence, not product code)

`nvidia-overlay-unlock\`: `extract*.py` / `*.txt` (JS + log mining),
`counts.py`, `patch.py`, `patch2.py`, `hotkey.py`, `sendhotkey.py`,
`mousetest.py`, `launch_medium.py`, `check_integrity.py`, staged/backup
dirs per patch, screenshots `screen2`–`screen8`. Reference corpus used:
`references\nvidia-reverse\docs\modules\ffbc5c…md` (GraphicsSetting.dll
interface list: `GetAIHDRSupport_V2`, `GetAIHDRState_V2`, `SetAIHDRState_V2`,
`GetAIDVCState`, …) and its decompiled pseudocode for field shapes.
