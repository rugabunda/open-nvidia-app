# Open NVIDIA App — Index

Documentation of the folders and files in this workspace.
Purpose: build an open, offline, telemetry-free controller that makes NVIDIA's
20 built-in filters work without the official app phoning home — driving
NVIDIA's own stack in place, copying/redistributing nothing. The reference
projects under `references/` are source material.

See the Scope section in [`AGENTS.md`](AGENTS.md) for the locked, filter-first
plan (goals, the 20 filters, and P0/P1/P2 tiers); the local working plan
(`PLAN.md`) is gitignored. This file only maps the folders; public milestones are
in [`docs/CHANGELOG.md`](docs/CHANGELOG.md).

Last inventoried: 2026-12-11.

---

## Top level

```
open-nvidia-app/
├─ references/                     Local-only research clones, gitignored (not on GitHub)
├─ src/                            Product code (Core, nvoc CLI, nvoc-gui WPF shell)
├─ tests/                          Dependency-free test runner
├─ patchers/                       Scenario tooling for the official app (not product code):
│                                  overlay_unlock_patcher.py + README/FINDINGS/narrative
├─ OpenNvidia.slnx                 Solution (net10.0-windows, no NuGet)
├─ Directory.Build.props           Shared build settings, version, warnings-as-errors
├─ AGENTS.md                       Agent rules: scope, transport policy, write safety, verification
├─ README.md                       Build/run guide and verified state
├─ PLAN.md                         Locked filter-first plan + GUI/.NET 10 amendment, local-only (gitignored)
├─ PROGRESS.md                     Running session log (INDEX at lines 14–68), local-only (gitignored)
├─ INDEX.md                        This file (project structure / index)
├─ LICENSE                         MIT
├─ THIRD_PARTY_NOTICES.md          Attribution for reference projects
├─ opencode.json                   Project MCP defaults, local-only (gitignored; machine-specific paths)
├─ snapshot1.zip                   Pre-build snapshot, local-only (gitignored)
└─ docs/                            Project reports + public changelog
   ├─ CHANGELOG.md                  Public milestone summary
   ├─ DRIVING NVIDIA'S NATIVE FILTERS OFFLINE — REVISED TECHNICAL REPORT.md
   └─ UNLOCKING NVIDIA'S AI FILTERS OFFLINE_ AN IMPLEMENTATION BLUEPRINT USING THE LOCAL MCP SERVER.md
```

| Item | Type | Description |
| --- | --- | --- |
| `references/` | dir | Third-party repositories and corpora cloned for study. Each subfolder is its own git repo. Study material, not a product dependency. Local-only: excluded by `.gitignore`, never pushed. |
| `patchers/` | dir | Scenario scripts against the *installed official* NVIDIA App (not `nvoc` product code): `overlay_unlock_patcher.py` (content-addressed, idempotent, rollback) with README, FINDINGS and the unlock narrative. Backups go to `%LOCALAPPDATA%\NvidiaOverlayUnlock\backups`; no NVIDIA files are stored in the repo. |
| `src/` | dir | Product code: `OpenNvidia.Core`, `OpenNvidia.Cli` (`nvoc`), `OpenNvidia.App` (`nvoc-gui`). |
| `tests/` | dir | Dependency-free console test runner for the Core library. |
| `OpenNvidia.slnx` | file | Solution containing Core, CLI, GUI and tests. |
| `Directory.Build.props` | file | TFM `net10.0-windows`, nullable, warnings-as-errors, version 0.1.0. |
| `AGENTS.md` | file | Working rules: filter-first scope, .NET 10 CLI + WPF GUI, MIT, transport policy, write safety, acceptance, verification. |
| `README.md` | file | What works, build/test commands, CLI/GUI usage, safety model. |
| `PLAN.md` | file | Locked scope: 20 filters, P0 (RTX HDR, RTX Dynamic Vibrance) → P1 (Details) → P2 (rest). Local-only, gitignored. |
| `PROGRESS.md` | file | Session log with a self-describing INDEX; dated sections at the bottom. Local-only, gitignored. |
| `LICENSE` / `THIRD_PARTY_NOTICES.md` | file | MIT licence; attribution for study material and interop patterns. |
| `opencode.json` | file | Enables the three MCP servers used while developing in this folder (machine-specific paths). Local-only, gitignored. |
| `.gitignore` | file | Keeps local-only material (`references/`, `versions/`, `*.zip`, `bin/`/`obj/`, logs, `.lnk`) out of git. |
| `snapshot1.zip` | file | User-created pre-build snapshot of the workspace (symlinks, not contents); local-only, gitignored. |
| `INDEX.md` | file | Folder/file inventory (this document). |
| `docs/` | dir | `CHANGELOG.md` (public milestone summary; detailed `PROGRESS.md` stays local-only), the Revised Technical Report, and the Implementation Blueprint. |

### Product code (P0, built 2026-12-11)

```
src/
├─ OpenNvidia.Core/                net10.0-windows class library
│  ├─ Nvapi/                       NVAPI status, DRS structs, function-pointer wrapper
│  ├─ Profiles/                    DRS session: resolve/list/read/write/save, app lookup
│  ├─ Programs/                    offline program detection (roots, exe index, DRS match)
│  ├─ Settings/                    P0 catalog, value codec, runtime ID discovery, full setting table
│  ├─ Hdr/                         BT.2408 / HLG tone-row math
│  ├─ Backup/                      SHA-256 DRS store backups + manifests
│  └─ Safety/                      elevation detection + fullscreen-game write guard
├─ OpenNvidia.Cli/                 `nvoc` console app (references Core)
├─ OpenNvidia.App/                 `nvoc-gui` WPF shell (references Core; dark/light theming)
│  └─ ViewModels/                  MainViewModel + Games/Profiles/Global targets
└─ ../tests/OpenNvidia.Tests/      dependency-free test runner (20 tests)
```

Design constraints: no NuGet packages; NVAPI/DRS is the only write path; every
write makes a verified backup first; no NVIDIA binaries or assets are copied.
The GUI and CLI share the same Core write path and guard. Live verification
status is recorded in `docs/CHANGELOG.md`, `README.md`, and the local session log
`PROGRESS.md` entry 5.

### How the references map to the plan

| Reference | Role in the plan |
| --- | --- |
| `nvidiaProfileInspector/` | P0 path — DRS/NVAPI profile editing (RTX HDR, RTX Dynamic Vibrance) via public DRS APIs. |
| `nv-lite/` | P0 path — NVAPI DRS usage and portable shell patterns; mostly a source, not to be built out as scaffolding. |
| `NvFilterStudio/` | P1 path — NVIDIA settings-store read/write and filter preset handling. |
| `nvidia-reverse/` | P1/P2 path — NvCamera IPC / protocol evidence needed to drive classic Freestyle filters offline. |
| `asdf-overlay/` | Deferred scaffolding — in-game UI/overlay only if core filters work first. |
| `old/` | Legacy local archive only: overlay hijack/exploit PoCs, discarded from the project from the outset. Not part of product code or cited. |

P1 transport: direct NvCamera IPC is the only product path
(`NVAPI/DRS → NvCamera → driver`). The NVIDIA App MCP server is not part of the
product (it requires NvContainer); see the Revised Technical Report and
`AGENTS.md`. Agent-side MCP entries in `opencode.json` are development tooling
only.

---

## `references/`

Seven reference trees, each a separate project. They fall into three groups:
overlay/surface libraries, NVIDIA settings/filter tools, and a static-analysis corpus.

```
references/
├─ asdf-overlay/               In-game overlay library (Rust + Node/Electron)
├─ nv-lite/                    Portable NVIDIA App alternative (C# / WPF)
├─ NvFilterStudio/             NVIDIA game-filter backup/editor (C# / WPF)
├─ nvidiaProfileInspector/     Driver-profile editor (C# / .NET Framework)
├─ nvidia-reverse/             Static-analysis corpus of NVIDIA install
└─ old/
   ├─ nvidia-overlay-exploit/  ImGui overlay PoC over NVIDIA overlay (C++)
   └─ nvidia-overlay-hijack/   ImGui overlay PoC over NVIDIA overlay (C++)
```

### `asdf-overlay/`

Blazing-fast, zero-copy in-game overlay library for Windows. Detects the host
renderer and hooks DirectX 9/11/12, OpenGL and Vulkan. Ships a code-signed overlay
DLL; used by Lyrs and Tosu. Mixed Rust + TypeScript/Node workspace.

```
asdf-overlay/
├─ .cargo/ .github/ .vscode/     Toolchain config, CI workflows, editor settings
├─ crates/                       Rust workspace members
│  ├─ client/                    Host-side client: attach/inject, IPC client
│  ├─ common/                    Shared types: events, IPC, requests (surface/window)
│  ├─ dll/                       Overlay DLL: IPC server, cursors, resources
│  ├─ egui/                      egui integration + window event plumbing
│  ├─ event/                     Event definitions
│  ├─ hook/                      Frida/gum-based hooking (C wrapper + bindings)
│  ├─ overlay/                   Core overlay: renderers (DX9/11/12, GL), surface, hooks
│  ├─ surface-util/              Surface capture and utilities
│  ├─ vulkan-layer/              Vulkan layer: instance/device/swapchain, renderer
│  ├─ window/                    Win32 window + message-loop hooking
│  └─ window-event/              Window input event types
├─ doc/                          mdBook documentation (SUMMARY, user/developer guides)
├─ examples/                     rust/ (egui-dll, input-capture, noise-rectangle, tao-wry-overlay); node/ (ingame-browser)
├─ packages/                     Node packages: core (napi bindings), electron
└─ xtask/                        Build/support tasks
```

Key files: `Cargo.toml`, `package.json`, `pnpm-workspace.yaml`, `README.md`.

### `nv-lite/`

Portable, open-source, zero-telemetry alternative to the official NVIDIA App
(beta v0.8.x). Real-time GPU/CPU monitoring, driver management, and key driver
setting tweaks. No installer, no background services, no account. C# / WPF
(`.NET`), MVVM structure.

```
nv-lite/
├─ src/
│  ├─ NVLite.App/                WPF UI
│  │  ├─ Assets/                 Icon + logo
│  │  ├─ Converters/             XAML value converters
│  │  ├─ ViewModels/             Dashboard, Driver, Settings view-models
│  │  ├─ Views/                  DashboardPage, DriverPage, SettingsPage, AboutPage
│  │  ├─ App.xaml(.cs)           App bootstrap
│  │  └─ MainWindow.xaml(.cs)    Main shell
│  └─ NVLite.Core/               Non-UI logic
│     ├─ Drivers/                Driver check/download/history (NVIDIA API)
│     ├─ Monitoring/             GPU/CPU/display sensors, HW monitor, CSV logger
│     ├─ Profiles/               DRS profiles + Nvapi (NVAPI DRS) bindings
│     └─ Settings/               App settings, startup
├─ tests/NVLite.Core.Tests/      xUnit tests (Monitoring, Profiles, Settings)
├─ Directory.Build.props         Shared MSBuild props
└─ NVLite.slnx                   Solution
```

Key files: `README.md`, `NVLite.slnx`, per-project `*.csproj`.

### `NvFilterStudio/`

Alpha tool to back up, edit and share NVIDIA game filters (Freestyle) presets by
reading/writing NVIDIA's own settings store. Not affiliated with NVIDIA; MIT.
C# / WPF with a CLI companion. Includes a self-implemented LevelDB reader/writer
and a share/export format.

```
NvFilterStudio/
├─ .github/                      CI, CodeQL, dependabot, issue/PR templates
├─ docs/                         FORMAT.md (store/share format notes), images/
├─ src/
│  ├─ NvFilterStudio.App/        WPF app
│  │  ├─ Assets/ Behaviors/ Themes/ ViewModels/
│  │  ├─ App.xaml(.cs), MainWindow.xaml(.cs), WindowPlacement.cs
│  │  └─ *.csproj
│  └─ NvFilterStudio.Core/       Library
│     ├─ Catalogue/              Filter catalogue + seed JSON
│     ├─ LevelDb/                CRC32C, log, manifest, SSTable, varint, write batch
│     ├─ Model/                  Control/filter entries, slots, presets, edit history
│     ├─ Share/                  Export/import, share codes, slot diff
│     └─ Store/                  Store locator/reader/writer, backup, codec
├─ tests/NvFilterStudio.Core.Tests/   xUnit tests mirroring Core (Catalogue, LevelDb, Model, Share, Store)
├─ tools/NvFilterStudio.Cli/     Command-line front-end (Program.cs)
├─ CLAUDE.md CHANGELOG.md CONTRIBUTING.md SECURITY.md README.md
└─ NvFilterStudio.slnx
```

### `nvidiaProfileInspector/`

Windows tool for editing NVIDIA driver profiles through the NVIDIA Driver
Settings API (DRS): view/edit global and per-app profiles, hidden settings,
export/import `.nip` backups. C# / .NET Framework 4.8.

```
nvidiaProfileInspector/
├─ .github/workflows/            Release workflow
├─ nvidiaProfileInspector/       Main project (solution lives here)
│  ├─ Cli/                       Command-line runner and parser
│  ├─ Common/                    DRS services (decrypt/import/scan/settings), cache, custom settings, helpers
│  ├─ Native/                    NVAPI/DRS P/Invoke
│  ├─ Services/                  App services
│  ├─ TinyIoc/                   IoC container
│  ├─ UI/                        WPF views/controls
│  ├─ Properties/                Assembly metadata
│  ├─ bin/ obj/                  Build output (Debug/Release net48)
│  ├─ App.xaml(.cs), AppBootstrapper.cs
│  ├─ CustomSettingNames.xml, Reference.xml
│  └─ nvidiaProfileInspector.csproj / .sln
├─ CLI.md RTX-HDR.md README.md   Docs
└─ npi_screenshot.png n1-016.png Images
```

### `nvidia-reverse/`

Static-analysis corpus and architectural study of `C:\Program Files\NVIDIA
Corporation` (snapshot 2026-11-11; NVIDIA App 11.0.9.585). Maps installation
paths and SHA-256 identities to PE metadata, disassembly, reconstructed C,
function inventories, strings, JS, native interfaces and Protobuf descriptors:
1,065 files inventoried, 131 PE images, ~1.18M functions decompiled. Documentation-
only repo (no buildable source).

```
nvidia-reverse/
├─ docs/
│  ├─ modules/                   Per-module analyses (one file per SHA-256 hash)
│  ├─ protocols/                 Recovered protocol descriptions
│  ├─ routines/                  Notable routine write-ups
│  ├─ modules.md protocols.md data-dictionary.md
├─ evidence/                     Coverage/evidence JSON and supporting data
├─ tools/                        Corpus query/processing scripts
├─ README.md NOTICE.md LICENSE   Provenance and overview
├─ SHA256SUMS.txt THIRD_PARTY_NOTICES.txt
└─ _config.yml
```

### `old/`

Legacy local archive only: early proof-of-concept overlays that draw over /
hijack the NVIDIA overlay. Both PoCs were discarded from the project from the
outset; the files remain on disk but are not cited, relied upon, or part of
the product.

```
old/
├─ nvidia-overlay-exploit/       C++ / ImGui, single-file nvovr.hpp implementation
│  ├─ include/                   nvovr.hpp (header-only overlay implementation)
│  ├─ third_party/imgui/         Dear ImGui + DX11 backend
│  ├─ main.cpp
│  └─ *.sln *.vcxproj(.user)
└─ nvidia-overlay-hijack/        C++ / ImGui DX11, PCH-based codebase
   └─ aio overlay/               VS project
      ├─ lib/                    dx11 overlay, imgui, timer
      ├─ src/main.cpp
      └─ *.vcxproj(.filters/.user), *.sln
```

---

## Notes

- Every folder under `references/` contains its own `.git` and was cloned from an
  external upstream; licensing travels with each (MIT / Apache-2.0 / etc.).
- `bin/` and `obj/` under `nvidiaProfileInspector/` are checked-in build outputs,
  not source.
- `nvidia-reverse/docs/modules/` is hash-named and large; open individual files
  rather than listing the directory.
