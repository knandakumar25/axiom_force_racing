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

- **`CyberGraveRevisionTwoControllerAndRivals` was intermittent; fixed on 2026-12-08.** Its lap record contained a kart reset: the scripted driver left the road (5 failures in 6 runs on the code before the `TimeTrial` split, 3 in 4 after it). Cause, inferred from the effect of the fix: Unity applies queued gamepad input once per rendered frame, so on slow frames the driver steered several physics steps late. The test now sets `Time.captureDeltaTime` to the physics step, giving one step per frame, and passed 5 runs in 5. Only the two Skyline revision 2 tests use this; the other scripted-driving tests still depend on frame rate and may need the same if they start failing.
- **Race traces are compared to step 700 only.** The first version ran 1200 steps. Around step 800 the throttle-only test kart hits a wall, and PhysX resolves that contact differently between runs (one run differed by 1.3 m, then more). The recorded baselines were trimmed, not re-recorded, so they still describe the code before restructuring.
- So the traces cover the countdown and the first seconds of driving. Later driving is covered only by the scripted-driver tests.
