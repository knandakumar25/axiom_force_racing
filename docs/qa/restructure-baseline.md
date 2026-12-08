# Restructure baseline (2026-12-08, before any code change)

| Check | Result |
|---|---|
| Unity EditMode + PlayMode (Editor 6000.6.12f1) | 157 of 157 passed, 1106 s |
| Backend `npm test` | 187 of 187 passed, 19 s |
| Unity console | 0 errors, 4 warnings |
| `tools/check-guids.ps1` | 4 errors, all in `Assets/Settings/DefaultVolumeProfile.asset` (references to scripts that no package provides; present before this work) |

Slowest tests: Apex Bastion rivals 187 s, Cyber Grave rivals 142 s, Rustrail gamepad 109 s, Docks gamepad 91 s.

Rollback copy: `Desktop/AxiomRacing-restructure-backups/phase-0/`.

## Test stability findings

- **`CyberGraveRevisionTwoControllerAndRivals` is intermittent.** Its failure is always the same: the lap record contains a kart reset, so the scripted driver left the road. Running it alone on the code before the `TimeTrial` split gave 2 failures in 4 runs, but the owner used the controls during 2 of those runs, so that comparison is **void**. Rerun on 2026-12-08 with the Editor left alone: old code 5 failures in 6 runs, split code 3 in 4 (one of them in a full run). The split did not cause it; the test is unreliable on this machine. The test drives a retired layout, so it is due to be replaced when the old tracks are removed.
- **Race traces are compared to step 700 only.** The first version ran 1200 steps. Around step 800 the throttle-only test kart hits a wall, and PhysX resolves that contact differently between runs (one run differed by 1.3 m, then more). The recorded baselines were trimmed, not re-recorded, so they still describe the code before restructuring.
- So the traces cover the countdown and the first seconds of driving. Later driving is covered only by the scripted-driver tests.
