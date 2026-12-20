
mcp server is the least of my concern, not even sure why you mentioned it in the previous respot. don't bother explaining.  mcp was created by anthropic for ai to utilize , its not a protocol used for anything else; it requires using vital vram by local models (currently 95% of my vram) that will not be accessible during gaming to even utilize the overlay; im surprised you even mentioned it... you should completely re-write that report.  everything else i asked for still stands.

Here is the new report:


# Driving NVIDIA's Native Filters Offline — Revised Technical Report

**Scope reset:** This replaces the previous report entirely. The target is the native stack only: **NVAPI/DRS → NvCamera → driver**, driven by a clean open-source controller with zero NVIDIA egress. One integrity note before the technical content: specific counts, pipe names, and port numbers in the earlier draft were not grounded in the corpus and are retracted. Live repo extraction wasn't available for this pass, so every claim below is tagged by confidence, and §4 gives the exact tracing protocol to pin fresh offsets for *your* driver version — which is more useful than stale addresses anyway, since everything private is version-locked.

**Your Q1 verdict up front:** yes, the "use without copying" path exists and is the right one. NVIDIA's filter assets already sit on disk and in the driver; your app only needs to send *control messages*. Two of the three filter classes can be driven today with public, documented APIs. The third (classic Freestyle) requires the IPC recovery work in §4.

---

## 1. What "built-in filters" actually are

There are three distinct classes, and they have completely different control surfaces:

| Class | Examples | Where it executes | What controls it | Offline status |
|---|---|---|---|---|
| **A. Driver-resident present-path features** | RTX HDR ("TrueHDR"), RTX Dynamic Vibrance, NIS sharpen/scale | Inside the driver's present pipeline | **DRS settings via public NVAPI** — no overlay, no NVIDIA user-mode processes at all | **Works offline today.** NvTrueHDR (emoose) is a working proof: per-game RTX HDR enablement via DRS with no app/overlay installed. NPI v3.0.2.1 exposes RTX Dynamic Vibrance + NVIDIA App overlay flags  |
| **B. NvCamera post-process filters** | Classic Freestyle: color grading, details/sharpen, vignette, etc. | `NvCamera32/64.dll` loaded **into the game process**, shaders from local disk | In-process IPC from the overlay; injection gated by DRS Ansel/allowlist flags | Assets are local; the *control channel* is the RE target (§4) |
| **C. Display-level** | Digital vibrance, color settings | Display pipeline | Public NVAPI display APIs | Trivial, fully offline, not per-game |

The strategic consequence: **Class A is a solved problem** — you can ship it this week with zero reverse engineering. Class B is the actual research project. Don't conflate them; the earlier draft did.

## 2. Control surfaces, ranked

**Surface 1 — NVAPI DRS (public API, highest stability).** `nvapi64.dll` exports essentially one function, `nvapi_QueryInterface(uint32 id)`; every API is resolved by ID. The DRS family (`NvAPI_DRS_*`) is **publicly documented** in `nvapi.h` from the open-source [NVIDIA/nvapi](https://github.com/NVIDIA/nvapi) repo — no disassembly needed. The semi-private part is individual *setting IDs*, and there's a clean trick: enumerate them at runtime by name instead of hardcoding (§4, Phase 1). DRS state lives in `C:\ProgramData\NVIDIA Corporation\Drs\nvdrsdb0.bin` / `nvdrsdb1.bin` — NPI works driver-only, proving no app dependency.

**Surface 2 — NVIDIA's own shipped tooling.** `NvCameraConfiguration.exe` (GFE-era path: `C:\Program Files\NVIDIA Corporation\Ansel\Tools\`; NVIDIA App may relocate it — locate via the corpus tree) is NVIDIA's own utility for Ansel/Freestyle enablement and allowlisting. It's a legitimate local control surface and a reference for what flags matter.

**Surface 3 — NvCamera in-process IPC (the Freestyle channel).** This is what the [nvidia-reverse corpus](https://github.com/dekus/nvidia-reverse) is *for*: it indexes NVIDIA App 11.0.9.585, NvContainer, FrameView SDK, and the whole `NVIDIA Corporation` tree . Treat it as a map, not a codebase. The transport (named pipe vs. shared section), message schema, and any caller validation are **recoverable but unverified** — §4 gives the protocol.

**Surface 4 — NvContainer plugin RPC.** Only relevant if tracing shows NvCamera's channel is brokered through the overlay backend rather than direct. Heavier, more entangled with telemetry; avoid unless Phase 2 proves it necessary.

## 3. Where the network dependency actually lives

The filter *shaders* are local files. Historically, what needed network was: GFE-era login/entitlement (removed in NVIDIA App), telemetry, OTA/feature-flag config fetches, and the game-optimization DB. The open question is whether NVIDIA App's overlay gates Freestyle on a config fetch at startup. **Don't guess — measure:**

```
Offline test protocol (one afternoon):
1. Baseline: driver + NVIDIA App, confirm filters work online.
2. Block ALL outbound traffic per-process for every NVIDIA binary
   (Windows Firewall per-app rules, or WFP allowlist-only).
3. Log attempted egress: pktmon capture + ETW Microsoft-Windows-DNS-Client.
   → This builds your authoritative, version-current blocklist from evidence.
4. Re-test each class:
   - RTX HDR via DRS only (expect: works, app not even installed)
   - Freestyle via official overlay (record the EXACT failure:
     UI grayed out? filter list empty? injection never happens?)
5. The failure point identifies the gating layer:
   UI config fetch  → stub the config locally / replace the UI (your app)
   backend check    → Surface 4 investigation
   NvCamera check   → Surface 3, patch-free bypass via message replay
```

**Telemetry surgery (independent of the above):**

| Component | Action | Verify |
|---|---|---|
| `NvTmRep.exe` + scheduled tasks `NvTmRepOnLogon_{GUID}` | Disable/delete tasks | Task Scheduler query |
| `HKLM\SOFTWARE\NVIDIA Corporation\Global\FTS` (`EnableRID*` values) | Set to 0 (verify on your install) | Registry export diff |
| `NvTelemetryAPI64.dll` / telemetry plugins under `NvContainer\plugins\` | Remove or stub; keep `NVDisplay.ContainerLocalSystem` itself | Process/module list |
| Historically documented endpoints: `telemetry.gfe.nvidia.com`, `telemetry.nvidia.com`, `gfwsl.geforce.com`, `events.gfe.nvidia.com` | Sinkhole/firewall — but treat the corpus string dumps + your DNS logs as authoritative for 11.0.9.585 | Zero egress during a 30-min gaming session |

## 4. Implementation blueprint — code-level

### Phase 1: DRS controller (ship first, no RE required)

Reference implementations: [NPI](https://github.com/Orbmu2k/nvidiaProfileInspector) (`nspector/Native/NVAPI/` for the QueryInterface ID table, `nspector/Common/DRS/` for session/profile logic — C#, matches the nv-lite shell) and [NvTrueHDR](https://github.com/emoose/NvTrueHDR) for the offline driver-filter pattern.

```csharp
// nvapi64.dll: one export, everything by ID.
[DllImport("nvapi64.dll")] static extern IntPtr nvapi_QueryInterface(uint id);
// NvAPI_Initialize = 0x0150E828 (ubiquitous; full table in NPI's NvAPI.cs / nvapi.h)

// Public DRS lifecycle (documented in nvapi.h):
//   NvAPI_DRS_CreateSession(out hSession)
//   NvAPI_DRS_LoadSettings(hSession)
//   NvAPI_DRS_FindProfileByName / CreateProfile("MyGame Profile")
//   NvAPI_DRS_CreateApplication(... appName = "game.exe" ...)   // per-game keying
//   NvAPI_DRS_SetSetting(hSession, hProfile, ref NVDRS_SETTING)
//   NvAPI_DRS_SaveSettings(hSession)
//   NvAPI_DRS_DestroySession(hSession)
```

**The robustness trick — discover setting IDs at runtime, never hardcode:**

```csharp
// NvAPI_DRS_EnumAvailableSettingIds(ids[], ref count)
// NvAPI_DRS_GetSettingNameFromId(id, out name)
// Match names containing: "TrueHDR", "Vibrance", "NIS", "Ansel", "Overlay", "Freestyle"
```

Cross-reference hits against NPI's `CustomSettingNames.xml` / `Reference.xml` (both updated in v3.0.2.1 with RTX Dynamic Vibrance and overlay flags ). This survives driver updates that renumber private IDs. Grep those XMLs for the same terms — the "NVIDIA App Overlay flags" entries are a discovery target in themselves.

### Phase 2: Find the private Freestyle trigger (this produces your real offsets)

The overlay enables filters by calling *undocumented* QueryInterface IDs. Recover them empirically in a throwaway research build:

```c
// Detour nvapi64!nvapi_QueryInterface inside NVIDIA Overlay.exe (research only).
// Log every (requested_id, returned_pointer, caller_return_address).
// Toggle one filter in the official UI. The DELTA in logged IDs between
// toggle-on and toggle-off = the private Freestyle control surface.
// Load nvapi64.dll in Ghidra at the logged pointers → those are your
// version-exact functions. Name them, document calling convention, done.
```

This yields genuine, current function references instead of recycled addresses from an unknown driver build. Run the same detour on the game process to see whether NvCamera itself calls back into NVAPI.

### Phase 3: Recover the NvCamera IPC

```
Transport discovery:
  Process Explorer → game process + overlay process → Handles view.
  Shared \Device\NamedPipe\* or Section objects between them = the channel.
  x64dbg breakpoints in NvCamera64.dll + overlay:
    CreateNamedPipeW / ConnectNamedPipe / CreateFileMappingW / MapViewOfFile
  Dump buffers at WriteFile / ReadFile on the identified handle.

Schema recovery:
  NVIDIA's stack uses protobuf (libprotobuf ships with NvContainer).
  protoc --decode_raw < captured.bin   (or blackboxprotobuf)
  → field numbers + wire types; reconstruct messages incrementally.
  Check corpus for embedded FileDescriptorProto blobs (strings scan) —
  many binaries embed serialized .proto descriptors; if present, you get
  the full schema for free.

Validation check:
  If NvCamera rejects your client, inspect the rejection path in Ghidra:
  pipe ACL? caller signature check? shared-secret handshake?
  Each has a different answer; document which before designing around it.
```

**Version pinning:** the corpus is 11.0.9.585 . Your offsets are valid only for the exact binaries you traced. Ship a version-detection layer that refuses to drive unknown builds rather than guessing.

### Phase 4: Per-game automation + product assembly

- Process watcher (ETW or `Win32_ProcessStartTrace`) → exe → apply DRS profile + NvCamera preset.
- Your own in-game config UI: [asdf-overlay](https://github.com/storycraft/asdf-overlay) (Rust, MIT/Apache-2.0, DX9/11/12/GL/Vulkan — verified earlier).
- Shell: [nv-lite](https://github.com/baldknobber/nv-lite) matches your spec (portable, zero-telemetry, monitoring + driver management)  — check its LICENSE before forking; it's been dormant since April 2026.
- Capture, if wanted: [GameHQ](https://github.com/UnderFusion/GameHQ) (GPL-3, keep as separate process) — no injection, no telemetry.
- State: local JSON. Network: none.

### Fallback matrix (be honest about failure modes)

| If… | Then… |
|---|---|
| NvCamera IPC has caller validation you can't cleanly satisfy | Class A features still ship fully offline via DRS; classic filters via ReShade (BSD-3) for single-player |
| Injection trigger is entangled with the signed overlay backend | Keep minimal official overlay as broker, telemetry stripped — least preferred, gray-area |
| Private IDs churn every driver release | Runtime name-enumeration (Phase 1) + version-gated IPC profiles |

## 5. Risk notes (brief, non-negotiable)

- **Anti-cheat:** NvCamera is NVIDIA-signed, which is its one genuine advantage over ReShade — but driving it in non-allowlisted games can still trip ACs. Default to single-player/allowlist. The overlay-hijack repos remain out of scope: they're cheat-scene techniques  with active detection cat-and-mouse , no license, and they require the official overlay running — the opposite of your goal.
- **Legal:** RE for interoperability is protected in some jurisdictions (EU Software Directive) and contractually restricted by NVIDIA's EULA elsewhere — know your jurisdiction. Never redistribute NVIDIA binaries, shader assets, or decompiled code; the corpus is documentation, your implementation must be clean-room against observed behavior. This is why "drive in place, never copy" is also the *legally* smart path, not just the technically smart one.

## 6. Immediate next actions

1. **This week:** Phase 1 DRS controller + runtime ID enumeration. RTX HDR / Dynamic Vibrance / NIS per-game, fully offline, zero RE. That alone is a shippable v0.1.
2. **In parallel:** the §3 offline test protocol on your machine — it definitively answers whether Freestyle's gate is UI, backend, or NvCamera, and produces the evidence-based egress blocklist.
3. **Then:** Phase 2 QueryInterface detour → Phase 3 IPC recovery, pinned to your exact driver. If you can share the corpus's NvCamera/NvContainer analysis files (or grant repo access in a session with working extraction tools), I can map the recovered schemas and functions directly instead of describing the method.

The bottom line unchanged from your instinct: **nv-lite shell + NPI's DRS layer + NVIDIA's own NvCamera driven in place**, with the corpus as the map and live tracing as the source of truth for offsets. No assets copied, no cloud, no AI anywhere in the loop.