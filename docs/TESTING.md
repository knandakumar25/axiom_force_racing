# Testing and code rules

## Commands

Run from the repository root.

```powershell
unity open ./DriftCircuit
unity command --project-path ./DriftCircuit test run --mode all --async-tests true --timeout 1800
unity command --project-path ./DriftCircuit test status
./tools/check-guids.ps1
docker compose up -d --wait db backend
docker compose exec -T backend npm test
./tools/website-smoke.ps1
```

The full Unity run takes about 20 minutes. Leave the Editor, keyboard and controller alone while it runs; the tests use virtual devices and real input can fail them. Do not edit files under `DriftCircuit/Assets/` during a run.

`check-guids.ps1` needs `uv` and the `unity-csharp-scripting` skill. It ignores the licensed vendor art, which has missing script references of its own.

`website-smoke.ps1` needs the sibling website checkout and its Compose site running.

To test backend changes without rebuilding the running container, use PowerShell (Git Bash rewrites the mount paths):

```powershell
docker compose run --rm --no-deps -T -v "./backend/src:/app/src:ro" -v "./backend/test:/app/test:ro" backend npm test
```

## What the tests cover

| Where | What |
|---|---|
| `Tests/EditMode/` | Rules, circuits, records, item logic, the API client and the room client |
| `Tests/PlayMode/TimeTrialPlayTests*.cs` | Driving, races, items and menus with virtual devices, grouped by area |
| `Tests/PlayMode/RaceBugTests.cs` | One regression test for each fixed race fault |
| `Tests/PlayMode/OnlineConnectionTests.cs` | The room client against a stand-in relay on this machine |
| `Tests/PlayMode/RaceSnapshotTests.cs` | Every served circuit as built, and the screens, compared as text |
| `backend/test/` | API, saves, leaderboard and relay |

## Snapshots

Baselines are in `DriftCircuit/Assets/DriftCircuit/Tests/Snapshots~/`. A difference fails the test. If the change is intended, delete the baseline, run the test (it writes a new one and reports a failure once), review the diff, and run again. Baselines whose names contain `-art` depend on the local Synty art and are not committed.

## Writing driving tests

A test that feeds input once per frame must fix the frame length, or it depends on the machine's speed: set `Time.captureDeltaTime = Time.fixedDeltaTime` and reset it to 0 afterwards. For logic that does not need input, set `Physics.simulationMode = SimulationMode.Script` and call `GameApp.StepRace()`.

## Unity rules

- Use the Windows Unity CLI for Editor work, imports and tests.
- The game must also work without the optional licensed Synty art.
- Time-trial record files must not change during other race modes; tests compare them byte for byte.

## API rules

- Rebuild after editing: `docker compose up -d --build backend`. Do not recreate a container the owner started without asking.
- This API and its data are separate from the main game's accounts stack.
- Read the PostgreSQL and Docker skills first.
