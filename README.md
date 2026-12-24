<p align="center">
  <img src="screenshots/splash-transparent.gif" width="544" alt="Open NVIDIA App splash screen">
</p>

<h1 align="center">Open NVIDIA App (<code>nvoc</code> / <code>nvoc-gui</code>)</h1>

An open-source, offline, zero-telemetry controller for NVIDIA's built-in
filters. **P0: RTX HDR and RTX Dynamic Vibrance** through the public NVAPI
Driver Settings (DRS) API, plus **P1 live classic filters**: the 18 Freestyle
filters driven in real time over NVIDIA's local MessageBus (AnselIpc) — with
real-time sliders and toggles. Experimental: an optional **2000-nit RTX HDR
ceiling unlock** (bundled per-GPU RtxHdrUnlock proxy builds, SM 8.6 RTX 30 and
SM 8.9 RTX 40). The official NVIDIA App is not required, **no internet
connection is required**, and no NVIDIA binaries are redistributed.

![Open NVIDIA App — RTX HDR 2000-nit experimental unlock, Dynamic Vibrance, Auto-selected game and live classic filters](screenshots/live-filters-and-auto.jpg)

**Version: 0.4.0**

## In-game overlay

Press **Ctrl+Alt+Z** (or the header **Overlay** button) while a game is running.

![Open NVIDIA App in-game overlay — RTX HDR, RTX Dynamic Vibrance and live classic filters](screenshots/overlay.jpg)

The compact overlay sits on top of the game: **Windows HDR** toggle, RTX HDR
mode and tone sliders (Peak brightness, Middle grey, Contrast, Saturation),
RTX Dynamic Vibrance, and the live classic-filter stack with Preview/Disable,
Add filter and per-filter sliders and toggles. Overlay-mode RTX HDR and Dynamic
Vibrance apply live to the running game and edits are saved to the driver
profile.

## Options

The **Options** tab holds app-wide settings:

- **Check for updates automatically** - anonymous GitHub Releases check
  (public API only; no account, token, identifiers or telemetry) at a chosen
  interval (default 3 hours; 1/3/6/12/24 h), with manual **Check now**, inline
  **Last checked**, and a release link. When a newer public release is found,
  a pinned in-app update card appears bottom-right with **Download update**,
  **Later**, and **Show changelog** (expands to a scrollable, formatted
  in-app changelog fetched from the release body). While an update is
  available, a **Changelog** button in Options reopens the card.
- **Features** - Auto-select running game, Claim NvCamera automatically,
  **Enable NVIDIA _nvtopps plugin** (orange checkbox with orange
  **(Required for RTX HDR)** text and an **(i)** popup explaining the
  SSD-write workaround, Display Container restart/admin requirement, and that
  disabling breaks live RTX HDR / Dynamic Vibrance with `-132`; enabling
  applies live immediately, disabling takes effect on the next game launch),
  immediate Preview for the selected live filter, then an **Experimental**
  subheading with **RTX HDR options (2000-nit unlock proxy panel)** below it.
- **Startup** - **Start with Windows** per-user
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` registration for
  `nvoc-gui.exe` (no admin required), optional **No splash screen on startup**
  and **Start minimized** (hidden to tray), plus **Create Start Menu shortcut**.
- **Minimize & tray** - dropdown listing the same three behaviors as the
  top-bar tray-cycle button: **1 Normal**, **2 Minimize to tray**,
  **3 Exit to tray**; persisted and synced both ways.
- **Overlay hotkey** — click **Change hotkey**, press a modifier + key
  (e.g. `Ctrl+Alt+Z`), persisted; `Esc` or leaving the window cancels, and an
  in-use combination restores the previous hotkey.
- **NVIDIA App** (near the bottom of Options) - detects the official app
  from the Windows uninstall registry and shows its version; **Uninstall
  NVIDIA App** confirms first, then launches NVIDIA's registered uninstaller
  elevated. The NVIDIA display driver stays installed.
- **Block NVIDIA driver telemetry via hosts** (below NVIDIA App, collapsed by
  default) - an expander with per-domain checkboxes that manage a marked
  managed block of `0.0.0.0` entries in the Windows hosts file (admin
  required): 25 core telemetry/analytics domains plus a separate **GeForce
  Experience / NVIDIA App (required for them to run properly)** section of 11
  app/service/account domains that breaks NVIDIA sign-in and updates. Each
  section has a **Select all** checkbox, and hovering a domain shows a role/
  impact tooltip. Driver check domains (`gfe.nvidia.com`,
  `gfswl.geforce.com`, `gfwsl.geforce.com`) stay unchecked and disabled while
  automatic driver checks are enabled and are removed from the hosts block
  when detected; DLSS/NGX update host `ngx.download.nvidia.com` is not
  included. The expander auto-collapses when you leave the Options tab, so
  returning to Options always shows it collapsed.

## Drivers

The **Drivers** tab shows the detected NVIDIA GPU and installed driver
(`nvidia-smi`) alongside the latest public release from NVIDIA's GFWSL
driver service (`getDispDrvrByDevid`, same endpoint as the official app;
anonymous, no account or telemetry from us). Switch between **Game Ready**
and **Studio** drivers, check again, open the **Download driver** or
**Release details** links, restart the NVIDIA driver from its own section
below the latest driver (**Restart NVIDIA driver**, runs `nvidia-smi -r` with
a UAC shield on the button), or use the **NVCleanstall** link to build a slim
driver install without NVIDIA telemetry or the NVIDIA App. Automatic background
checks are on by default at a selectable interval (1/3/6/12/24 h, default
6 h) and show a tray notification when a newer driver is available. The
GFWSL query is minimized (live-tested): GPU PCI ID, Windows version, 64-bit,
laptop flag, DCH and driver type only.

## What works today

| Capability | State |
| --- | --- |
| NVAPI/DRS session, driver version, profile enumeration | verified live |
| Runtime setting-ID discovery (`nvoc discover`) | verified live (TrueHDR rows named by the driver) |
| Read RTX HDR / Dynamic Vibrance rows from any profile | verified live |
| Create/delete a named profile (with DRS backup) | verified live |
| Dynamic Vibrance enable/intensity/saturation writes (unelevated) | verified live, read-back checked |
| RTX HDR driver-row write (`0x00432F84`, `0x1077A11A`) | implemented; needs elevation (`--elevate`) |
| RTX HDR overlay tone rows (enable, peak, middle grey, contrast, saturation) | DRS writes verified live; live V2 NVAPI apply (`SetTrueHDRParams` + display id) verified live; middle grey 10-100 |
| RTX HDR **2000-nit ceiling unlock** (experimental, `RtxHdrUnlock` proxy) | verified live on RTX 3080 Ti / driver 621.47 (SM 8.6 build; peak >1100 registers after game restart); upstream Ada SM 8.9 build bundled |
| Windows HDR toggle, Launch game (unelevated when app is elevated), tray, overlay | verified live |
| Pre-write DRS store backup (SHA-256 verified) | verified live |
| Fullscreen-game write guard | implemented (D3D fullscreen/presentation only) |
| WPF GUI: profile search, P0 controls, apply/reload/reset, discovery scan | verified rendering + reads live |
| WPF GUI: Games / Profiles / Global tabs | verified rendering; Games detection and the full settings table read live |
| Program detection (`nvoc programs`) | verified live: 1,031 executables scanned, 52 driver-profile matches |
| Games tab: right-click hide/show, persisted in `%LOCALAPPDATA%\OpenNvidia\hidden-programs.json` | verified live (hide, filter, re-show, store round-trip) |
| Full driver-settings table (`nvoc settings <profile> --all`) | verified live: 200 settings exposed by driver 621.47 |
| Curated default settings view (NVIDIA App style; legacy toggle) | verified live: 14 default rows, 23 with the legacy group, on driver 621.47 |
| GUI driver-settings editing (NPI-style, DWORD/boolean/enum) | editing bindings verified live; writes reuse the verified DRS write+backup path |
| Live classic filters: MessageBus client, AnselIpc codec, `NvCameraSession`, Live filters panel (Enable arms and auto-connects when the game runs, Disable cancels and clears the active live stack; Claim NvCamera closes the official overlay hosts and claims `Ansel:NvCameraControl`; 18-filter catalogue, add/remove/reset stack, real-time sliders and booleans) | verified live on Cyberpunk 2077 (IPC 7.9.0, 18 filters + 1 stack filter after Claim; Disable cleared an active Auto Depth of Field filter 1→0; `Details.fx` at stack 0, Vignette Intensity 50→85→50 read-back, GUI add + slider drag confirmed) |
| Games tab **Auto**: follows the running game (foreground first, else latest started) and selects its profile | verified live (auto-selected Cyberpunk 2077 in under a minute) |
| Offline classic-filter presets: 18-filter/73-control catalog, IndexedDB `FilterPresets_v1` editor, guarded overlay-closed store I/O, `nvoc filters list/show` (read-only) | Core verified with 8 synthetic-fixture tests; live store read confirmed |

"Verified" means observed on this machine (RTX 3080 Ti, driver 621.47). Values
read from the existing `Clair Obscur: Expedition 33` profile matched the
locally recorded RTX HDR values exactly (enable, driver flags `0x06`, allow,
game filters, peak 1100, contrast 125, saturation -25).

## Build

Requires the .NET SDK 10 and an NVIDIA driver (x64).

```powershell
dotnet build OpenNvidia.slnx -c Release
```

Outputs:

- CLI: `src/OpenNvidia.Cli/bin/Release/net10.0-windows/nvoc.exe`
- GUI: `src/OpenNvidia.App/bin/Release/net10.0-windows/nvoc-gui.exe`

Tests are dependency-free:

```powershell
dotnet run --project tests/OpenNvidia.Tests/OpenNvidia.Tests.csproj -c Release
```

## GUI (`nvoc-gui`)

Launch `nvoc-gui.exe` or `dotnet run --project src/OpenNvidia.App -c Release`.
A short WPF-native splash (logo pop-in, orbit arc, glow pulse and loading sweep)
plays while profiles and GPU info initialize, then fades into the main window.

Three tabs, like the NVIDIA App's *Program Settings* / *Global Settings* pages:

- **Games** — programs detected on this PC that the driver has a profile for.
  Roots are scanned in priority order: per-drive `Games` folders, Steam
  appmanifests, Epic manifests, EA/Origin and Ubisoft/GOG registry entries, then
  uninstall-registry entries filtered by driver-profile name tokens. *Include
  every installed program* adds the full registry sweep and Program Files;
  *Show name-collision matches* reveals executables whose file name only collides
  with a profile (Git's `wc.exe`, Photoshop's `convert.exe`). *Add location…*
  adds a custom folder. Every entry is resolved with
  `NvAPI_DRS_FindApplicationByName`, the same lookup the NVIDIA App does through
  `Nvapp.Nvcplplugin.GetProfileNameFromExe`. Right-click a row to hide it;
  *Show hidden (n)* brings hidden rows back, dimmed with a `hidden` caption and
  a *Show in list* menu item. The hidden set is keyed by normalized executable
  path and persists in `%LOCALAPPDATA%\OpenNvidia\hidden-programs.json`.
- **Profiles** — search and select any of the ~8,000 DRS profiles.
- **Global** — the driver-wide profile. The settings table defaults to the
  curated view below; the *All driver settings* / *Stored in profile* modes are
  one selector away.

Shared detail pane for all three tabs:

- RTX HDR, RTX Dynamic Vibrance, and Classic filters are collapsible expanders
  (same arrow style as the Options telemetry section), expanded by default;
  each section's expanded/collapsed state is remembered across app restarts in
  `gui-settings.json`.
  Headers keep the controls compact: RTX HDR has title, info, Experimental,
  Windows HDR and Reset on one line; Dynamic Vibrance has title, Enable,
  requirements info icon and Reset on one line; Classic filters header has
  the title on the left and enabled state right-aligned
  with the description and Live filters panel collapsing below.
- RTX HDR: mode `Off` / `Driver` / `Overlay`, Allow and Game Filters toggles,
  and the overlay tone sliders (peak, middle grey, contrast, saturation).
- RTX Dynamic Vibrance: enable, intensity, saturation.
- When an automatic check detects a newer NVIDIA driver, a custom themed
  notification card appears bottom-right, stays topmost until dismissed, and
  offers **Release details**, **TechPowerUp** mirror link, **Later**, and
  **Download driver** (official NVIDIA link) actions.
- Only changed rows are written; rows that are absent/default display neutral
  values instead of pretending to be set.
- Apply always backs up the DRS store and verifies read-back. Elevated rows
  (driver HDR) show a warning and a **Restart as administrator** button.
- Reload, Reset P0 rows, and a runtime driver-ID discovery scan.
- Dark theme by default (NVIDIA-green accent, custom dark chrome) with a
  Dark/Light selector in the header. The choice persists in
  `%LOCALAPPDATA%\OpenNvidia\gui-settings.json`, and the tray icon right-click
  menu follows the same dark/light palette and updates immediately on switch.

The driver-settings table is editable in NVIDIA Profile Inspector style for
DWORD settings. Its view selector defaults to **Default (NVIDIA App style)**:
the curated gaming-relevant defaults (frame-rate limiter, low-latency,
power mode, vertical sync, resizable BAR, RTX HDR / Dynamic Vibrance, the DLSS
overrides, and friends) with the legacy group behind a *Legacy settings*
toggle — matching is by driver-reported name, so nothing is vendored. Switch to
*All driver settings* for the full 200-row table or *Stored in profile* for
only what this profile explicitly sets. booleans and short enumerations use a combo box built from the
driver's accepted values, other DWORDs take a hex/decimal field, and rows that
differ from the driver default are highlighted. Right-click a row to reset it to
the driver default, undo its edit, or copy its setting ID. *Apply settings*
writes only changed rows through `NvAPI_DRS_SetSetting` after a SHA-256-verified
DRS backup, with the fullscreen guard and read-back verification; writes that
need administrator rights show the **Restart as administrator** button.
Non-DWORD (binary/string) rows stay read-only. Inherited values render
NVIDIA-App-style (`Global - Off`, `Use global - Allow (Default)`), well-known
values show friendly labels (e.g. Vertical Sync's *Use 3D application
setting*), booleans show Off/On, and everything else falls back to raw hex —
the driver exposes no labels offline. Option lists merge the driver's enumerated
values with known values and are deduplicated: Maximum pre-rendered frames
offers 0–8 even though this driver enumerates only `[0, 0xFF]`. The two P0
filters keep their dedicated preset controls above; the raw table is an advanced
escape hatch.

The main window is the desktop configuration shell; the compact in-game overlay
(header **Overlay** button or **Ctrl+Alt+Z**) sits on top of the running game
and applies RTX HDR, Dynamic Vibrance and live classic-filter edits live.

## Usage

```powershell
nvoc status
nvoc profiles --filter "Stellar"
nvoc get "Stellar Blade"
nvoc get "Stellar Blade" hdr.enable
nvoc discover --filter "TrueHDR,Vibrance,Ansel"
nvoc doctor

# Detected programs and driver settings (read-only)
nvoc programs
nvoc programs --broad --all --json
nvoc settings global
nvoc settings global --all

# RTX Dynamic Vibrance (unelevated)
nvoc dv "Stellar Blade" on --intensity 30 --saturation 20
nvoc dv "Stellar Blade" status

# RTX HDR driver path (two rows need elevation -> UAC)
nvoc hdr "Stellar Blade" on --elevate
nvoc hdr "Stellar Blade" status

# RTX HDR overlay tone rows (no elevation; only clearing a non-zero
# driver-flags row needs elevation)
nvoc hdr "Stellar Blade" on --overlay --peak 1000 --gamma 2.2 --saturation -25

# Windows HDR on the primary display (no elevation; same as Win + Alt + B)
nvoc windows-hdr status
nvoc windows-hdr on

# Apply RTX HDR / Dynamic Vibrance live to the running game over NVAPI
# (Windows HDR must be on for RTX HDR; --pid N overrides auto-detection)
nvoc hdr "Stellar Blade" on --overlay --peak 1200 --live
nvoc dv "Stellar Blade" on --intensity 30 --live

# Experimental 2000-nit ceiling unlock (bundled per-SM RtxHdrUnlock proxy)
nvoc unlock status
nvoc unlock on "D:\Games\Stellar Blade\bin\x64"
nvoc unlock off "D:\Games\Stellar Blade\bin\x64"

# Live classic filters over the game's NvCamera MessageBus
nvoc live list
nvoc live stack --json
nvoc live add "Auto Depth of Field"
nvoc live set 0 "Speed" 65
nvoc live set 0 "Invert Depth Z-Axis" off
nvoc live remove 0
nvoc live reset 0
nvoc live reset --all

# Backups and raw writes
nvoc backup --label before-tuning
nvoc backup --list
nvoc set "Stellar Blade" dv.intensity 40
nvoc set "Stellar Blade" 0x00ABAB22 40
nvoc reset "Stellar Blade" dv.intensity
```

Global options: `--dry-run`, `--elevate`, `--json`, `--version`, `--help`.

### How writes are made safe

1. NVAPI/DRS is the only write path; the `.bin` store is never hand-edited.
   The driver owns locking and atomicity.
2. Every real write first copies `nvdrsdb0.bin`, `nvdrsdb1.bin` and
   `nvdrssel.bin` to `%LOCALAPPDATA%\OpenNvidia\backups\<timestamp>-...`,
   verifying the copies by SHA-256.
3. Writes are refused while Windows reports a fullscreen D3D app or
   presentation mode. Borderless-windowed games are not detectable this way.
4. `--elevate` relaunches through UAC only when a requested row requires it.

## RTX HDR: two different paths

- **Driver path** (`hdr.driver-flags` non-zero): driver-side tone mapping.
  Requires elevation for `0x00432F84` and `0x1077A11A`. The four tone rows are
  ignored on this path. DRS profile edits take effect when the game next starts.
- **Overlay path** (`hdr.driver-flags` = 0): the peak/middle-grey/contrast/
  saturation rows. `nvoc-gui` applies them live to the running game via the
  same private NVAPI calls NvBackend uses for the official overlay sliders
  (`NvAPI_SYS_SetTrueHDRParams` V2 struct `0x3001C`: display id, process
  id, enabled, peak sent as requested 400–2000 (the app no longer clamps live
  peak to the display's reported max so >1100 targets reach the kernel when the
  unlock proxy is active), middle grey 10–100, contrast+100, saturation+100;
  RTX Dynamic Vibrance via
  `NvAPI_Set_DeepDVC_Intensity`, `0x0678AF11`), using
  `nvapi64.dll!nvapi_QueryInterface`. The display id is resolved like
  NvBackend: process window → monitor device name → NVIDIA display handle
  (`0x35C29134`) → display id (`0x4575DD94`); the legacy 20-byte V1 struct
  (`0x10014`) returned OK but did not activate RTX HDR. No NVIDIA App process
  is needed; DRS rows are also saved for the next launch. Middle grey is valid
  10–100 (the driver rejects higher values); contrast and saturation are
  -100..100. `nvoc hdr ... --overlay` computes the rows (BT.2408 paper white,
  gamma).

Do not expect both sets of tone controls to act at once; they are alternatives.

### Launch game

The detail header has a **Launch game** button for any selected target mapped to an
installed game executable (scan results and custom scan locations): it runs the
game's exe directly. If `nvoc-gui` is elevated, the launch goes through
`explorer.exe` so the game starts at normal medium integrity rather than
inheriting administrator rights.

### Experimental 2000-nit RTX HDR ceiling unlock

Driver 621.47's `truehdr_drtm` CUDA kernel hard-clamps highlights around 1000
nits (hard-coded `1.001` tolerance and `1.0` clamp), so the overlay path's Peak
brightness stops registering above ~1000 and tops out below the panel's true
~1365-nit native-HDR peak. There is no DRS/NVAPI switch for this — lifting it
requires patching the kernel constants in the game process via the external
GPL-3.0 **RtxHdrUnlock** proxy (https://github.com/JeanueOW/rtx-hdr-unlock).

- Tick **Experimental** beside the RTX HDR title to reveal the option
  (persisted in `gui-settings.json`). Unticked hides it. The RTX HDR `i` icon
  explains the requirements on hover: Windows HDR on, in-game HDR off.
- The panel shows `Unlock 2000-nit RTX HDR ceiling` with a **RtxHdrUnlock
  proxy** hyperlink to the maintainer's project and an `i` hover box with the
  full explanation.
- Verified per-architecture builds are bundled in `third_party/rtx-hdr-unlock/`
  and copied next to `nvoc-gui.exe`:
  - **SM 8.6 (RTX 30-series):** local SM 8.6 port of upstream v0.0.2, confirmed
    on RTX 3080 Ti / driver 621.47.
  - **SM 8.9 (RTX 40-series Ada):** upstream v0.0.2 official release asset,
    upstream-verified on drivers 616.92–635.05.
  - Other GPUs (SM 7.5 Turing, SM 12.x Blackwell): unverified; the toggle is
    disabled and the detected-GPU line points to upstream for updates.
- The app detects GPU, driver and compute capability via `nvidia-smi` and picks
  the matching build (`RtxHdrUnlock-sm86.dll` / `RtxHdrUnlock-sm89.dll`). A
  custom DLL can still be forced with `NVOC_RTX_HDR_UNLOCK_DLL`.
- Tick copies the proxy into the selected game's executable folder as the
  first free name of `dxgi.dll`, `winmm.dll`, `version.dll`, `winhttp.dll`
  (existing files are never overwritten). **Restart the game**, then set Peak
  brightness above 1000 (up to 2000). Untick removes the proxy; restart to
  restore stock behavior. System driver files are never modified; mismatched
  kernels are rejected safely (`RtxHdrUnlock.log` in the game folder).

## Layout

```
open-nvidia-app/
├─ OpenNvidia.slnx                 Solution
├─ Directory.Build.props           net10.0-windows, warnings-as-errors, version
├─ src/OpenNvidia.Core/            NVAPI/DRS, catalog, discovery, HDR math, backup, safety
├─ src/OpenNvidia.Cli/             `nvoc` command line
├─ src/OpenNvidia.App/             `nvoc-gui` WPF shell
├─ tests/OpenNvidia.Tests/         dependency-free test runner
├─ AGENTS.md                       Project rules and current decisions
├─ docs/CHANGELOG.md               Public milestone summary
├─ docs/                           Technical report + implementation blueprint
├─ screenshots/                    README screenshots (not attached to releases)
└─ patchers/                       Official-app scenario tooling, not product code:
                                   overlay_unlock_patcher.py (RTX HDR overlay unlock,
                                   content-addressed + idempotent, --status/--dry-run/
                                   --apply/--rollback) + FINDINGS and narrative docs
```

### Patchers

`patchers/overlay_unlock_patcher.py` unlocks the official app's Alt+F3 RTX HDR
sliders (support flag / peak fallback / slider-disable binding) plus the NPI
visibility of DRS `0x00980896`; it re-applies cleanly after NVIDIA App updates
and has `--rollback`. The remaining gates are environmental and manual on
purpose: Windows HDR on, `nvoc set <game> game-filters 1` with the game closed,
and a `NvContainerLocalSystem` restart. Details: `patchers/README.md`,
`patchers/FINDINGS.md`.

## Scope

P0 is filter-only: RTX HDR and RTX Dynamic Vibrance, with a desktop configuration
GUI as the P0 shell. Per-game auto-detection, the compact in-game filter overlay
and live classic filters are shipped; additional monitoring dashboards, capture
and stats overlays are deferred. See the Scope section in `AGENTS.md`; the local
working plan (`PLAN.md`) is gitignored. Public milestones are in
[`docs/CHANGELOG.md`](docs/CHANGELOG.md).

## Licence

MIT. Reference projects under `references/` keep their own licences and are
local-only study clones (excluded by `.gitignore`); see `THIRD_PARTY_NOTICES.md`.
No NVIDIA binaries, shaders, assets or schemas are redistributed.

## Releases

Pushing a `v*` tag runs `.github/workflows/release.yml`: tests, self-contained
single-file `nvoc` and `nvoc-gui` (`win-x64`) builds, the matching
`docs/CHANGELOG.md` section as release notes, and assets
`nvoc-cli-<version>-win-x64.zip` and `nvoc-gui-<version>-win-x64.zip`. Binaries
are never committed to the repository; screenshots stay in the repository only
and are not attached to releases.
