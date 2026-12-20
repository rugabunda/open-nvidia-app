# patchers — official-app scenarios

Scenario tooling for the **official NVIDIA App** (not product code, not part
of `nvoc`/`nvoc-gui`). Each scenario gets one script plus its evidence notes.

| Scenario | Script | Notes |
| --- | --- | --- |
| Overlay RTX HDR slider unlock (Windows HDR gate, slider-disable binding, DRS `game-filters`), reapply after NVIDIA App updates | `overlay_unlock_patcher.py` (+ `test_patcher.py`) | `FINDINGS.md`, `NVIDIA-OVERLAY-UNLOCKED.md` |

## Overlay unlock patcher

```powershell
python patchers\overlay_unlock_patcher.py --status    # per-patch APPLIED/PENDING
python patchers\overlay_unlock_patcher.py --dry-run   # preview; writes nothing
python patchers\overlay_unlock_patcher.py --apply     # patch JS + NPI Reference.xml
python patchers\overlay_unlock_patcher.py --rollback  # restore latest backup (or STAMP)
```

- **Content-addressed**: overlay chunks are located by marker strings, so it
  survives NVIDIA App updates that rename `main.<hash>.js` / `48.<hash>.js`.
  Unknown layouts abort with nothing written.
- **Idempotent**: `--apply` twice is a no-op; verify with `--status`.
- **Backups**: timestamped copies + `manifest.json` (SHA-256 before/after) go
  to `%LOCALAPPDATA%\NvidiaOverlayUnlock\backups\<stamp>` — never into this
  repo (no NVIDIA file copies are stored here).
- **Not automated on purpose**: enable Windows HDR, `nvoc set <game>
  game-filters 1` with the game closed, and restart `NvContainerLocalSystem`
  (manual Overlay launches get no mouse capture; a service restart requires a
  game relaunch).
- Self-test: `python patchers\test_patcher.py` (fixtures from the investigation
  backup folder; override with `NVOC_PATCHER_FIXTURES`).

Rollback = `--rollback`, or copy the two JS files back and restart the
container service. Reapply after every NVIDIA App update.
