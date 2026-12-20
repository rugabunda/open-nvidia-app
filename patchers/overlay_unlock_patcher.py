#!/usr/bin/env python3
"""NVIDIA Overlay unlock patcher (reapply after NVIDIA App updates).

Patches, idempotently and with backups:
  v1  osc main.*.js / 48.*.js  - force isAIHDRSupported, peak fallback 400/1600
  v2  osc 48.*.js              - ppeGameRelaunchInfo(t) -> return !1 (slider gate)
  ref Reference.xml           - unhide 0x00980896 "Game Filters Enable" in NPI

Does NOT do one-time environment fixes (Windows HDR on, DRS game-filters=On
via nvoc, NvContainerLocalSystem restart) - see ../FINDINGS.md.

Usage:
  python overlay_unlock_patcher.py --status
  python overlay_unlock_patcher.py --dry-run
  python overlay_unlock_patcher.py --apply
  python overlay_unlock_patcher.py --rollback [stamp|latest]
Chunk files are detected by content markers (hashed names change per build).
"""
import argparse, datetime, hashlib, json, os, pathlib, re, shutil, subprocess, sys

DEFAULT_OSC = pathlib.Path(r"C:\Program Files\NVIDIA Corporation\NVIDIA App\osc")
DEFAULT_REF = pathlib.Path(r"D:\Games\#Tweaks\#FSR3\#nvidiaProfileInspector\nvidiaProfileInspector\Reference.xml")
# Keep NVIDIA binaries (file copies) out of the repo: backups live under
# %LOCALAPPDATA%\NvidiaOverlayUnlock\backups by default.
BACKUP_ROOT = pathlib.Path(os.environ.get("LOCALAPPDATA", pathlib.Path.home())) / "NvidiaOverlayUnlock" / "backups"

# (target, old, new) - target: "main" | "48"
V1 = [
    ("main", b"this.isAIHDRSupported=se.isSupported", b"this.isAIHDRSupported=!0"),
    ("main", b"this.maxPeakBrightness=se.maxPeakBrightness", b"this.maxPeakBrightness=se.maxPeakBrightness||1600"),
    ("main", b"this.minPeakBrightness=se.minPeakBrightness", b"this.minPeakBrightness=se.minPeakBrightness||400"),
    ("main", b"this.isAIHDRSupported=!1,this.constructErrorItem", b"this.isAIHDRSupported=!0,this.constructErrorItem"),
    ("main", b"this.isAIHDRSupported=ae.globalSupport", b"this.isAIHDRSupported=!0"),
    ("48", b"this.ppeService.isAIHDRSupported=r.isSupported", b"this.ppeService.isAIHDRSupported=!0"),
    ("48", b"this.trueHDRPeakBrightnessMin=r.minPeakBrightness", b"this.trueHDRPeakBrightnessMin=r.minPeakBrightness||400"),
    ("48", b"this.trueHDRPeakBrightnessMax=r.maxPeakBrightness", b"this.trueHDRPeakBrightnessMax=r.maxPeakBrightness||1600"),
    ("48", b"this.ppeService.maxPeakBrightness=r.maxPeakBrightness", b"this.ppeService.maxPeakBrightness=r.maxPeakBrightness||1600"),
    ("48", b"this.ppeService.minPeakBrightness=r.minPeakBrightness", b"this.ppeService.minPeakBrightness=r.minPeakBrightness||400"),
]
V2_DONE = re.compile(rb"ppeGameRelaunchInfo\(t\)\{return !1\}")
V2_BODY = re.compile(rb"ppeGameRelaunchInfo\(t\)\{.*?disablePeakBrightnessSlider")
REF_RE = re.compile(rb"(<HexSettingID>0x00980896</HexSettingID>.*?<Hidden>)(true|false)(</Hidden>)", re.S)

def sha(b): return hashlib.sha256(b).hexdigest()

def find_chunk(osc: pathlib.Path, marker: bytes) -> pathlib.Path:
    hits = []
    for f in sorted(osc.glob("*.js")):
        try:
            if marker in f.read_bytes(): hits.append(f)
        except OSError:
            pass
    if len(hits) != 1:
        raise SystemExit(f"ABORT: marker {marker!r} found in {len(hits)} osc files (expected 1): {[h.name for h in hits]}")
    return hits[0]

class Patcher:
    def __init__(self, osc, ref, backup_root):
        self.osc, self.ref, self.backup_root = osc, ref, backup_root
        self.main_path = find_chunk(osc, b"AihdrUnSupportedErrors")
        self.chunk48_path = find_chunk(osc, b"ppeGameRelaunchInfo")
        self.data = {"main": self.main_path.read_bytes(), "48": self.chunk48_path.read_bytes()}
        self.ref_data = ref.read_bytes() if ref.exists() else None

    def statuses(self):
        out = []
        for target, old, new in V1:
            d = self.data[target]
            # several `new` strings start with `old` (e.g. "...=x||1600"), so
            # check the new string first; old-as-substring remains counted.
            if d.count(new) >= 1: st = "APPLIED"
            elif d.count(old) == 1: st = "PENDING"
            else: st = f"UNKNOWN(old={d.count(old)},new={d.count(new)})"
            out.append((f"v1 {target}: {old[:48]!r}", st))
        d48 = self.data["48"]
        st = "APPLIED" if V2_DONE.search(d48) else ("PENDING" if V2_BODY.search(d48) else "UNKNOWN")
        out.append(("v2 48: ppeGameRelaunchInfo body", st))
        if self.ref_data is None:
            out.append(("ref: Reference.xml unhide 0x00980896", "MISSING-FILE"))
        else:
            m = REF_RE.search(self.ref_data)
            st = "UNKNOWN(no entry)" if not m else ("APPLIED" if m.group(2) == b"false" else "PENDING")
            out.append(("ref: Reference.xml unhide 0x00980896", st))
        return out

    def apply(self):
        sts = self.statuses()
        for name, st in sts: print(f"  {st:22} {name}")
        if any(st.startswith("UNKNOWN") for _, st in sts):
            print("ABORT: UNKNOWN state (app version changed?) - nothing written"); return 2
        pending = [(n, s) for n, s in sts if s == "PENDING"]
        if not pending:
            print("Nothing to do: all patches already applied."); return 0
        try:
            r = subprocess.run(["tasklist", "/FI", "IMAGENAME eq NVIDIA Overlay.exe"], capture_output=True, text=True)
            if "NVIDIA Overlay.exe" in r.stdout:
                print("WARNING: NVIDIA Overlay is running. Files will be patched in place; restart the\n"
                      "NvContainerLocalSystem service afterwards (and relaunch any running game).")
        except Exception:
            pass
        stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
        bdir = self.backup_root / stamp
        (bdir / "osc").mkdir(parents=True, exist_ok=True)
        (bdir / "ref").mkdir(parents=True, exist_ok=True)
        manifest = {"stamp": stamp, "files": {}}
        targets = {"main": self.main_path, "48": self.chunk48_path}
        newdata = dict(self.data)
        for target, old, new in V1:
            if self.data[target].count(new) == 0:  # only PENDING patches (idempotent)
                newdata[target] = newdata[target].replace(old, new)
        newdata["48"], n = V2_BODY.subn(b"ppeGameRelaunchInfo(t){return !1}disablePeakBrightnessSlider", newdata["48"], count=1)
        assert n in (0, 1)
        newref = self.ref_data
        if self.ref_data is not None:
            newref, n = REF_RE.subn(rb"\g<1>false\g<3>", self.ref_data, count=1)
            assert n == 1
        for key, path in targets.items():
            if newdata[key] != self.data[key]:
                shutil.copy2(path, bdir / "osc" / path.name)
                manifest["files"][path.name] = {"target": str(path), "backup": f"osc/{path.name}",
                                                 "sha_before": sha(self.data[key]), "sha_after": sha(newdata[key])}
                path.write_bytes(newdata[key])
                print(f"patched {path.name} sha256={sha(newdata[key])}")
        if newref != self.ref_data:
            shutil.copy2(self.ref, bdir / "ref" / self.ref.name)
            manifest["files"][self.ref.name] = {"target": str(self.ref), "backup": f"ref/{self.ref.name}",
                                                "sha_before": sha(self.ref_data), "sha_after": sha(newref)}
            self.ref.write_bytes(newref)
            print(f"patched {self.ref.name}")
        (bdir / "manifest.json").write_text(json.dumps(manifest, indent=2))
        print(f"Backup: {bdir}")
        print("Next: restart NvContainerLocalSystem service, relaunch game, restart NPI.")
        return 0

    def rollback(self, which):
        if which in (None, "latest"):
            dirs = sorted([d for d in self.backup_root.iterdir() if d.is_dir()]) if self.backup_root.exists() else []
            if not dirs: print("No backups found."); return 2
            bdir = dirs[-1]
        else:
            bdir = self.backup_root / which
        mf = json.loads((bdir / "manifest.json").read_text())
        for name, info in mf["files"].items():
            src = bdir / info["backup"]; dst = pathlib.Path(info["target"])
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src, dst)
            ok = sha(dst.read_bytes()) == info["sha_before"]
            print(f"{'OK ' if ok else 'FAIL'} restored {dst} sha_before={info['sha_before'][:12]}")
        print(f"Rolled back from {bdir}")
        return 0

def main():
    ap = argparse.ArgumentParser(description=__doc__)
    g = ap.add_mutually_exclusive_group(required=True)
    g.add_argument("--status", action="store_true")
    g.add_argument("--dry-run", action="store_true")
    g.add_argument("--apply", action="store_true")
    g.add_argument("--rollback", nargs="?", const="latest", metavar="STAMP")
    ap.add_argument("--osc-dir", default=str(DEFAULT_OSC))
    ap.add_argument("--reference-xml", default=str(DEFAULT_REF))
    ap.add_argument("--backup-root", default=str(BACKUP_ROOT))
    a = ap.parse_args()
    p = Patcher(pathlib.Path(a.osc_dir), pathlib.Path(a.reference_xml), pathlib.Path(a.backup_root))
    print(f"main chunk: {p.main_path.name}\n48 chunk:   {p.chunk48_path.name}")
    if a.status or a.dry_run:
        for name, st in p.statuses(): print(f"  {st:22} {name}")
        if a.dry_run:
            pend = [n for n, s in p.statuses() if s == "PENDING"]
            print(f"dry-run: {len(pend)} pending, nothing written.")
        return 0
    if a.apply: return p.apply()
    if a.rollback is not None: return p.rollback(a.rollback)

if __name__ == "__main__":
    sys.exit(main())
