# Third-party notices

`open-nvidia-app` is MIT licensed (see `LICENSE`). `references/` holds local
study clones of third-party repositories; each keeps its own licence.
`references/` is local-only and excluded from version control (`.gitignore`),
so none of those clones are redistributed with this repository. No upstream
source is vendored into `src/` or `tests/`. The bundled `third_party/rtx-hdr-unlock/`
GPL-3.0-only builds and sources are described below.

## Reference projects

| Project | Upstream | Licence | Role / what was used |
| --- | --- | --- | --- |
| [nvidiaProfileInspector](https://github.com/Orbmu2k/nvidiaProfileInspector) (`references/nvidiaProfileInspector`) | https://github.com/Orbmu2k/nvidiaProfileInspector | MIT | DRS P/Invoke surface, setting IDs, curated setting names, and the local `RTX-HDR.md` verification record; cited in `src/OpenNvidia.Core/Nvapi/NvDrsTypes.cs`, `Hdr/HdrCalculator.cs`, `Settings/SettingCatalog.cs`, `SettingLabels.cs` |
| [nv-lite](https://github.com/baldknobber/nv-lite) (`references/nv-lite`) | https://github.com/baldknobber/nv-lite | MIT (see `references/nv-lite/LICENSE`) | Compact NVAPI DRS wrapper patterns (implementation study; nothing vendored) |
| [NvFilterStudio](https://github.com/6uhrmittag/NvFilterStudio) (`references/NvFilterStudio`) | https://github.com/6uhrmittag/NvFilterStudio | MIT | Backup-before-write discipline; settings-store format context (`docs/FORMAT.md`) and filter/control metadata (bounds, steps, defaults in its MIT seed catalogue) restated with attribution for the offline classic-filter layer; cited in `src/OpenNvidia.Core/Settings/ClassicFilters.cs`, `ClassicFilterCatalog.cs`, `ClassicFilterPresets.cs`, `FilterStore.cs`, `FilterStoreIo.cs` |
| [nvidia-reverse](https://github.com/dekus/nvidia-reverse) (`references/nvidia-reverse`) | https://github.com/dekus/nvidia-reverse | Mixed: CC-BY-4.0 and MIT, with NVIDIA/third-party-derived analysis artifacts under their owners' terms — see `references/nvidia-reverse/LICENSE` and `NOTICE.md` | Static-analysis corpus of the installed NVIDIA stack (NVIDIA App 11.0.9.585, captured 2026-11-11): NvCamera / `GraphicsSetting.dll` evidence and MCP tool schemas used for P1/P2 research; cited in `patchers/NVIDIA-OVERLAY-UNLOCKED.md` (`references/nvidia-reverse/docs/modules/ffbc5c.md`) |
| [asdf-overlay](https://github.com/storycraft/asdf-overlay) (`references/asdf-overlay`) | https://github.com/storycraft/asdf-overlay | MIT OR Apache-2.0 (see `LICENSE-MIT`, `LICENSE-APACHE`) | Study only for deferred in-game overlay work; not used in product code |

`references/old/` (`nvidia-overlay-exploit` and `nvidia-overlay-hijack`) is
legacy local material only: both PoCs were discarded from this project from
the outset and are not part of the build, product code, or project design.
The files remain on disk under `references/` (gitignored) and are not cited
or relied upon.

### nvidia-reverse attribution

`nvidia-reverse` splits its material into three categories under its own
`LICENSE`: (1) original documentation, analysis prose, catalogs, inventories,
coverage data, cross-references, extracted interface schemas and other
human-authored text under **CC-BY-4.0**; (2) software in `tools/` under **MIT**;
(3) reconstructed C, disassembly, PE metadata and extracted strings,
descriptors and resources produced from NVIDIA and third-party software, which
remain the property of their respective copyright holders and are not
redistributed by this project.

Required attribution for categories 1 and 2, as stated by upstream:

> dekus, "NVIDIA software reverse engineering" (2026),
> https://github.com/dekus/nvidia-reverse

The upstream NVIDIA App installation that corpus documents is NVIDIA
Corporation's software; its distributed third-party notices are preserved
upstream in `evidence/text/` via `THIRD_PARTY_NOTICES.txt`.

## Bundled third-party binaries

| Project | Upstream | Licence | Role / what is bundled |
| --- | --- | --- | --- |
| [RtxHdrUnlock](https://github.com/JeanueOW/rtx-hdr-unlock) (`third_party/rtx-hdr-unlock/`) | https://github.com/JeanueOW/rtx-hdr-unlock (Copyright (C) 2026 EdLovecraft) | **GPL-3.0-only** (`third_party/rtx-hdr-unlock/LICENSE`, `NOTICE`) | Optional experimental proxy that raises the RTX HDR kernel's internal 1000-nit ceiling to 2000 nits in the game process. Bundled builds: `RtxHdrUnlock-sm86.dll` (local SM 8.6 port from the included modified source) and `RtxHdrUnlock-sm89.dll` (upstream v0.0.2 Ada release asset). Sources, build scripts, upstream README and port notes are in `third_party/rtx-hdr-unlock/`. |

## Trademarks

NVIDIA, RTX, RTX HDR, RTX Dynamic Vibrance, Freestyle and related marks are
trademarks of NVIDIA Corporation. This project is not affiliated with or
endorsed by NVIDIA. No NVIDIA binaries, shaders, filter assets, protobuf
schemas or settings data are redistributed.
