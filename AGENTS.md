# AGENTS.md — open-nvidia-app

Marker: `open-nvidia-app-agents v2` (updated 2026-12-11)

## Project in one line

An open-source, offline, zero-telemetry controller whose single purpose is making
**NVIDIA's 20 built-in filters work without the official app phoning home.**
From-scratch build; nothing copied or redistributed — NVIDIA's own stack is
driven in place.

## Scope (locked) — see the table below; local working plan: `PLAN.md` (gitignored)

| Tier | Filters | Path |
| --- | --- | --- |
| **P0** | RTX HDR, RTX Dynamic Vibrance | Driver-resident, public DRS/NVAPI. Ship as v0.1. |
| **P1** | Details | Classic Freestyle; needs NvCamera IPC recovery. First real RE milestone. |
| **P2** | The other 17 filters | Same NvCamera channel as P1 — mostly "add the message/preset". |

**Filter-first means filter-only.** A desktop configuration shell (WPF GUI) is
now part of P0 (user request, 2026-12-11). Still deferred until P0 *and* P1 work
offline, and cut if they slow the core: per-game auto-detection, in-game
UI/OSD/overlay, monitoring dashboard, capture, stats overlays.

## Stack and repo

- **Stack: C#/.NET 10, CLI + WPF GUI.** `net10.0-windows`; .NET SDK 10,
  WindowsDesktop runtime 10 observed on this machine. Matches
  `nvidiaProfileInspector`, `nv-lite` and `NvFilterStudio`, which solve
  NVAPI/DRS P/Invoke.
- **Display name: Open NVIDIA App.** Binaries stay `nvoc` (CLI) and `nvoc-gui`
  (GUI).
- **This workspace is the repo.** Product code lives in `src/` and `tests/`;
  `references/` remains study material and is not product scaffolding.
- **Licence: MIT.** Vendoring permissively licensed reference code is allowed
  **with attribution** — keep the upstream licence file and name the source.
  NVIDIA assets are never vendored (rule 3).
- git **is** initialised for GitHub (user decision, 2026-12-20; supersedes the
  2026-12-09 decision to stay un-versioned). `.gitignore` keeps `references/`,
  `versions/`, `*.zip`, `bin/`/`obj/`, logs and `.lnk` files local-only; never
  commit NVIDIA evidence or third-party clones.

## Layout

```
open-nvidia-app/
├─ PLAN.md                    Locked plan + 2026-12-11 GUI/.NET 10 amendment, local-only (gitignored)
├─ INDEX.md                   Folder/file inventory + how references map to tiers
├─ PROGRESS.md                Running session log (INDEX at lines 14–96), local-only (gitignored)
├─ TODO.md                    Living backlog, local-only (gitignored); update as items complete
├─ README.md                  Build/run guide, verified state, safety model
├─ patchers/                  Scenario tooling for the *official* app (not product code):
│                             overlay_unlock_patcher.py — RTX HDR slider/overlay unlock,
│                             content-addressed + idempotent + rollback; see patchers/README.md
├─ src/
│  ├─ OpenNvidia.Core/        NVAPI/DRS, catalog, discovery, program scan, HDR math, backups, safety
│  ├─ OpenNvidia.Cli/         `nvoc` command line
│  └─ OpenNvidia.App/         `nvoc-gui` WPF shell (P0; Games / Profiles / Global tabs)
├─ tests/OpenNvidia.Tests/    dependency-free runner
├─ versions/                  Max-compression source/build backups (see versions/README.md)
├─ docs/                      Project reports
│  ├─ DRIVING NVIDIA'S NATIVE FILTERS OFFLINE — REVISED TECHNICAL REPORT.md
│  └─ UNLOCKING NVIDIA'S AI FILTERS OFFLINE_ AN IMPLEMENTATION BLUEPRINT USING THE LOCAL MCP SERVER.md
└─ references/                Cloned third-party source material (each its own git repo)
   ├─ nvidiaProfileInspector/ P0 — DRS/NVAPI profile editing (.NET Framework 4.8, WPF)
   ├─ nv-lite/                P0 — NVAPI DRS usage, portable-shell patterns (C#/WPF)
   ├─ NvFilterStudio/         P1 — NVIDIA settings-store read/write, LevelDB, presets (C#/WPF + CLI)
   ├─ nvidia-reverse/         P1/P2 — static-analysis corpus of the NVIDIA install (docs/evidence only)
   ├─ asdf-overlay/           Deferred — in-game overlay library (Rust + Node)
   └─ old/                    Legacy local archive only: hijack/exploit PoCs, discarded from the project
```

## Rules for agents

1. **Filter-first.** Do not start any deferred feature while P0 or P1 is
   unproven. If asked for scaffolding beyond the P0 shell, say what tier it
   blocks and offer the core work instead.
2. **Offline is the acceptance test.** A mechanism that only works while the
   official NVIDIA App is installed, running, or online does not satisfy the
   goal. State explicitly which of those a change requires.
3. **No redistribution.** Never copy NVIDIA binaries, shaders, filter assets,
   protobuf schemas or settings data into this repo. Drive the installed stack in
   place.
4. **No injection or hooking on the core path.** The `old/` PoCs hook and inject;
   that is out of scope for the filter controller. The WPF GUI is an out-of-game
   configuration shell, not an overlay.
5. **Write safety.**
   - Write **through the NVAPI/DRS APIs only** — never raw-edit the `.bin` profile
     store. The API owns locking and atomicity.
   - Back up the `.bin` files first and verify the copies by SHA-256 before
     writing. The backup is a safety net, not the write path.
   - Never write while a game is running (fullscreen D3D/presentation guard; the
     GUI and CLI both enforce it).
6. **Evidence over inference.** Cite exact paths and line numbers from
   `references/`; mark anything unverified as "assumed" and name the command or
   file that would settle it. `nvidia-reverse/docs/modules/` is hash-named and
   large — open specific files, never dump the directory.
7. **Keep docs honest.** Update `PLAN.md` / `INDEX.md` /
   `PROGRESS.md` when scope, layout or decisions change; never let them describe
   work that does not exist. Leave proof-style verification claims out of public
   docs and commits - no "Verified live in <game>: ..." or step-by-step test
   testimony. State what changed and the behavior plainly; keep live-test
   evidence in `PROGRESS.md` or the agent's local report.
8. **Runtime discovery first.** Prefer `NvAPI_DRS_EnumAvailableSettingIds` +
   `GetSettingNameFromId` (`nvoc discover`, Core `SettingDiscovery`) over new
   hardcoded IDs. Hardcoded IDs remain a verified fallback and are
   driver-version sensitive.
9. **Options tab order.** Keep the NVIDIA App card (status + Uninstall
   NVIDIA App) near the bottom of the Options tab - below Overlay hotkey - and
   put the collapsed-by-default **Block NVIDIA driver telemetry via hosts**
   expander directly beneath it, above the version footer (core telemetry
   section + **GeForce Experience / NVIDIA App (required for them to run
   properly)** section, each with Select all, per-domain hover tooltips, no
   per-domain info icons; auto-collapse when leaving Options). Keep Startup
   directly above Minimize & tray. In Features keep the order Auto-select
   running game, Claim NvCamera automatically, Enable NVIDIA _nvtopps plugin
   (orange checkbox + orange "(Required for RTX HDR)" + (i) popup with full
   explanation), Preview the selected live filter immediately, then an
   Experimental subheading with RTX HDR options (2000-nit unlock proxy panel)
   below it.

## Transport policy (revised 2026-12-11)

- **P0: NVAPI/DRS only.** No NVIDIA user-mode process is required; this matches
  the Revised Technical Report ("Class A is a solved problem").
- **P1/P2: direct NvCamera IPC** (`NVAPI/DRS → NvCamera → driver`), driven in
  place, with the official app not running. This is the only product path.
- **The NVIDIA App MCP server is not part of the product.** It requires
  NvContainer, and the Revised Technical Report rejects it as a dependency.
  The 2026-12-09 "fallback/oracle" policy is withdrawn; agent-side MCP use is
  incidental tooling, never shipped or required by `nvoc`/`nvoc-gui`.

## v0.1 acceptance (RTX HDR + RTX Dynamic Vibrance)

- Both filters apply, and their sliders adjust **in real time with parity to the
  NVIDIA App overlay**.
- Proven with the NVIDIA App's processes killed — killing the related PIDs is an
  accepted test technique. The app is ultimately unnecessary.
- Network must not be required.

## Verification

Prove "it works" with both:

1. **Live game + frame comparison** — toggle the filter on a real game, capture
   before/after frames, confirm the image changes as expected.
2. **Driver-state readback** — confirm the DRS/profile store holds the intended
   values and the driver reports the feature active.

Network-blocked runs are the offline proof; a claim of "offline" is not credible
from a machine where the app is merely installed and idle.

**UI testing (user, 2026-12-11):** GUI verification runs must target the
secondary monitor (or a separate virtual desktop) when one exists — never drive
the primary display with synthetic mouse/keyboard input. Prefer `PrintWindow`
captures and UI Automation patterns (select/toggle/value) over cursor movement;
if a test instance must be launched, park it on monitor 2 first.

## Local environment (observed 2026-12-09)

- GPU: NVIDIA GeForce RTX 3080 Ti, driver **621.47** (`nvidia-smi` on PATH).
- `C:\Program Files\NVIDIA Corporation\NVIDIA App` is installed, so P0 can be
  exercised here.

## Commands

- Build: `dotnet build OpenNvidia.slnx -c Release` (warnings are errors; no NuGet).
- Tests: `dotnet run --project tests/OpenNvidia.Tests/OpenNvidia.Tests.csproj -c Release`
  (dependency-free runner; exit 0 = pass).
- CLI: `src/OpenNvidia.Cli/bin/Release/net10.0-windows/nvoc.exe` (`status`,
  `discover`, `profiles`, `profile`, `get`, `set`, `hdr`, `dv`, `backup`,
  `reset`, `doctor`).
- GUI: `src/OpenNvidia.App/bin/Release/net10.0-windows/nvoc-gui.exe` (WPF shell;
  profile search, P0 rows, apply/reload/reset, discovery scan, dark/light theme).
- TFM: `net10.0-windows`. WPF requires `InvariantGlobalization=false` (set in the
  App project).

## Commits

- **Every completed change gets its own professional commit, pushed to `main`
  promptly.** Do not batch unrelated changes into one commit, and do not leave
  verified work uncommitted between sessions.
- **Format: Conventional Commits** - `<type>(<scope>): <imperative summary>`
  plus a body explaining what changed and why. No proof-style "Verified live
  in ..." narration in the commit body.
  Types: `feat`, `fix`, `refactor`, `style`, `docs`, `test`, `chore`.
  Scopes: `app`, `core`, `cli`, `nvcamera`, `agents`, `readme`, `release`.
  The summary names the user-visible outcome, not the implementation steps.
- **Verify before committing:** Release build with 0 warnings, tests green,
  and a live check for live-testable behavior; report results to the user
  locally rather than writing proof-style claims into public docs or commits.
- **Commit only through the git-identity wrapper**
  (`D:\C\playpen\.plugins\OpenCode\git-identity\git-id.cmd`, on PATH as
  `git-id`) with a `-F` message file. Bare `git commit` fails without
  configured identity by design — never set `git config` identity and never
  print identity/credential details.
- **Push to `origin/main` after each commit**, unless the user says to hold.
  **Tags and releases only when the user asks** (published release is `v0.4.0`;
  hold new tags until told to cut one).

## Version backups

**Version scheme:** the public release line is **`0.4.0`**. Local development
builds use an unpadded **`0.4.0.N`** counter in `Directory.Build.props` →
`<LocalBuildNumber>`. Build with the current counter, save the pair labelled
with that version, then increment the counter for the next build. Keep the local
counter out of public-facing docs/commit messages.

After **every major completion** (milestone reached, feature shipped, P0/P1 gate
passed, or before a risky refactor), back up the current version under
`./versions/` with maximum compression:

- `versions/YYYYMMDD-HHMM-<version>-<label>-source.zip` — `src/`, `tests/`,
  `icons/`, solution and build props, root docs, licences, `opencode.json`, and
  the two reports under `docs/`. **Exclude** `references/`, `snapshot1.zip`,
  `versions/`, and every
  `bin/` + `obj/` folder.
- `versions/YYYYMMDD-HHMM-<version>-<label>-build.zip` — staged Release outputs
  for CLI, GUI, Core and tests, plus `BUILD-INFO.txt`.

Use 7-Zip with maximum compression and verify:

```powershell
7z a -tzip -mx=9 versions\<stamp>-<version>-<label>-source.zip <explicit source list>
7z a -tzip -mx=9 versions\<stamp>-<version>-<label>-build.zip .
7z t versions\<stamp>-<version>-<label>-source.zip
7z t versions\<stamp>-<version>-<label>-build.zip
```

Add the new pair to the table in `versions/README.md` (never rewrite older
rows) and note the file counts/sizes. Never delete an older archive without
asking.

## Progress log

`./PROGRESS.md` — INDEX at **lines 14–96**. Read the INDEX first, open only the
body range you need; after any meaningful step append a dated body section at the
end and add a matching index line with its range, then recompute with
`rg -n '^## ' PROGRESS.md`.

`./TODO.md` is the living backlog — update it as items complete (tick + date +
version) alongside the progress entry; it is not a history log.

## Open questions (unresolved — do not assume answers)

- Whether the NvCamera IPC transport can be reached with the app's processes
  killed, or whether some NvContainer service must stay alive.
- Driver-version support matrix beyond 621.47.
- RTX HDR overlay tone rows and Dynamic Vibrance apply live to the running game
  through `nvapi_QueryInterface`: `NvAPI_SYS_SetTrueHDRParams` (`0x71FC0FF2`) V2
  struct `0x3001C` with NVIDIA display id (resolved from the game window's
  monitor via `NvAPI_GetAssociatedNvidiaDisplayHandle` `0x35C29134` and
  `NvAPI_DISP_GetDisplayIdFromDisplayHandle` `0x4575DD94`; legacy V1 struct
  `0x10014` returns OK but does not activate) and `NvAPI_Set_DeepDVC_Intensity`
  (`0x0678AF11`), no NVIDIA App process needed (derived from NvBackend64.dll
  reverse pseudocode). Peak is sent 400–2000 as requested (not clamped to the
  display's reported 1100, so the optional unlock proxy can act above 1000/1100),
  middle grey 10–100 (driver rejects 200 with NVAPI_INVALID_ARGUMENT),
  contrast/saturation -100..100 → bytes +100. In-game HDR must be off (Windows
  HDR on) for RTX HDR / Dynamic Vibrance to act.
  Driver-mode RTX HDR still applies at next launch. Live visual confirmation:
  middle grey changes brightness in Cyberpunk 2077 and Dynamic Vibrance works.
- Optional 2000-nit ceiling unlock: stock truehdr_drtm kernels clamp at ~1000
  nits (hard-coded constants); no DRS/NVAPI toggle exists. RTX HDR card has a
  persisted Experimental checkbox beside the title; when on, a panel shows the
  unlock checkbox, RtxHdrUnlock hyperlink + info box, steps and detected
  GPU/SM/driver line. Per-arch builds bundled in third_party/rtx-hdr-unlock:
  RtxHdrUnlock-sm86.dll (local SM 8.6 port, confirmed RTX 3080 Ti/621.47) and
  RtxHdrUnlock-sm89.dll (upstream v0.0.2 Ada official asset). GPU/SM/driver
  detected via nvidia-smi compute_cap; unverified SMs disable the toggle and
  point to upstream. Toggle copies/removes proxy in selected game folder
  (dxgi/winmm/version/winhttp, never overwriting); restart required.
  Upstream JeanueOW/rtx-hdr-unlock v0.0.2 (10d5321, Dec 3 2026) had no new
  commits/releases; upstream is Ada SM 8.9 only, SM 8.6 is our port.
- The write guard detects fullscreen D3D/presentation only; borderless games
  are not detectable through `SHQueryUserNotificationState`.
- GUI-to-live-game parity and the elevated apply flow are untested end-to-end.
