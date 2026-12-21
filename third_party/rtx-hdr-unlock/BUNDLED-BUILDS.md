# Bundled RtxHdrUnlock builds (GPL-3.0-only)

External project: https://github.com/JeanueOW/rtx-hdr-unlock
Original notice: Copyright (C) 2026 EdLovecraft. Licensed GPL-3.0-only (see `LICENSE` / `NOTICE`).

Two prebuilt proxy DLLs are bundled for the app's experimental 2000-nit RTX HDR
ceiling option, selected by the GPU's compute capability:

| File | GPU | Origin |
| --- | --- | --- |
| `RtxHdrUnlock-sm86.dll` | SM 8.6 (RTX 30-series) | Local port of upstream v0.0.2 (`10d5321`) built from `src/`/`tools/` here for SM 8.6; confirmed on RTX 3080 Ti, driver 621.47 (`PATCH_READY peak=2000 ... carriers=4 written`). |
| `RtxHdrUnlock-sm89.dll` | SM 8.9 (RTX 40-series Ada) | Official upstream `v0.0.2` release asset `RtxHdrUnlock.dll` (511,488 bytes), copied verbatim. Verified by upstream on drivers 616.92, 617.42, 621.01, 621.14, 635.05. |

## SM 8.6 port changes vs upstream

Only the device gate was changed so SM 8.6 Ampere GPUs are admitted (upstream
hard-codes SM 8.9):

- `src/unlock_core.h`: `kSupportedSm` `89` -> `86`; CUDA device check `minor == 9` -> `minor == 6`.
- `tools/build_proxy.ps1`: local tool paths and a PowerShell 5-compatible hash fallback.
- `tools/generate_proxy_exports.py`: accept the installed `ml64` dialect (`option casemap:none` removed).

The source files in `src/` and `tools/` are the exact sources the SM 8.6 build
was compiled from; upstream `README.md` is included unchanged.
