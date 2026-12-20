"""Self-test for overlay_unlock_patcher.py.

Uses the pristine 11.0.9.585 chunks captured during the 2026-12-12 unlock
investigation (kept outside the repo at D:\\C\\playpen\\.troubleshooting\\
nvidia-overlay-unlock\\backup-20261212-030200 -- override with
NVOC_PATCHER_FIXTURES). Sandbox and backups go to %TEMP%.
"""
import hashlib, os, pathlib, shutil, subprocess, sys, tempfile

HERE = pathlib.Path(__file__).parent
FIXTURES = pathlib.Path(os.environ.get(
    "NVOC_PATCHER_FIXTURES",
    r"D:\C\playpen\.troubleshooting\nvidia-overlay-unlock\backup-20261212-030200"))
REF_ORIG = pathlib.Path(
    r"D:\Games\#Tweaks\#FSR3\#nvidiaProfileInspector\nvidiaProfileInspector\Reference.xml.bak-before-unhide-00980896")
SB = pathlib.Path(tempfile.gettempdir()) / "nvoc-patcher-testsandbox"
OSC = SB / "osc"; REF = SB / "Reference.xml"; BK = SB / "backups"
ORIG_MAIN = "e337b0db37fef702124c2ab2913d46157c249f7b58b7ca00ffc3d48f3adb5250"
ORIG_48 = "038fdf094ac5ca9a6dd53d91c9b896e452ce969593e059eb80495caa8aec00ef"
NEW_MAIN = "834c9267d97b5538211735ce33cd8d12bb83292a6e33d178c641bdeebfde6ed3"
NEW_48 = "f0fa874595b901c2c01cee28aea65d65aa22af65d757ae7a832566f216847e72"

def sha(p): return hashlib.sha256(pathlib.Path(p).read_bytes()).hexdigest()
def run(*args):
    r = subprocess.run([sys.executable, str(HERE/"overlay_unlock_patcher.py"), *args,
                        "--osc-dir", str(OSC), "--reference-xml", str(REF), "--backup-root", str(BK)],
                       capture_output=True, text=True)
    print(r.stdout); print(r.stderr, file=sys.stderr)
    assert r.returncode == 0, r.returncode
    return r.stdout

assert FIXTURES.exists(), f"fixtures missing: {FIXTURES} (set NVOC_PATCHER_FIXTURES)"
assert REF_ORIG.exists(), f"pristine Reference.xml backup missing: {REF_ORIG}"
if SB.exists(): shutil.rmtree(SB)
OSC.mkdir(parents=True)
main_f = next(FIXTURES.glob("main.*.js")); f48 = next(FIXTURES.glob("48.*.js"))
shutil.copy2(main_f, OSC / main_f.name); shutil.copy2(f48, OSC / f48.name)
shutil.copy2(REF_ORIG, REF)
ref_orig_sha = sha(REF)
assert sha(OSC/main_f.name) == ORIG_MAIN and sha(OSC/f48.name) == ORIG_48
print("setup: originals in place")

out = run("--status"); assert "PENDING" in out and out.count("PENDING") >= 10, out
print("PASS status=PENDING on pristine")

run("--dry-run")
assert sha(OSC/main_f.name) == ORIG_MAIN and sha(OSC/f48.name) == ORIG_48 and sha(REF) == ref_orig_sha
print("PASS dry-run wrote nothing")

run("--apply")
assert sha(OSC/main_f.name) == NEW_MAIN, sha(OSC/main_f.name)
assert sha(OSC/f48.name) == NEW_48, sha(OSC/f48.name)
assert b"<Hidden>false</Hidden>" in REF.read_bytes()
print("PASS apply hashes match known patched hashes")

out = run("--status"); assert "PENDING" not in out
print("PASS status=APPLIED after apply")

run("--apply")  # idempotent
assert sha(OSC/main_f.name) == NEW_MAIN and sha(OSC/f48.name) == NEW_48
print("PASS second apply is a no-op")

run("--rollback", "latest")
assert sha(OSC/main_f.name) == ORIG_MAIN and sha(OSC/f48.name) == ORIG_48 and sha(REF) == ref_orig_sha
print("PASS rollback restores originals")
print("ALL TESTS PASS")
