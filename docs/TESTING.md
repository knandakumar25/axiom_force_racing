# Testing and code rules

## Which tests to run

Run only the tests the change affects: the test classes or methods that cover the changed code and the code that calls it. Run the full suite only when the owner asks. Say which tests ran and that the rest did not.

## Commands

Run from the repository root.

```powershell
unity open ./DriftCircuit
unity command --project-path ./DriftCircuit test run --mode editor --async-tests true            # all edit-mode tests, quick
unity command --project-path ./DriftCircuit test run --mode playmode --filter <class or method> --async-tests true
unity command --project-path ./DriftCircuit test run --mode all --async-tests true --timeout 3600  # full run: only when asked
unity command --project-path ./DriftCircuit test status
./tools/check-guids.ps1
backend/.venv/Scripts/python backend/manage.py serve  # to play against the API; tests do not need it (set PORT=8001 to match the game's default URL, otherwise it listens on 8000)
backend/.venv/Scripts/python backend/manage.py test
./tools/website-smoke.ps1
```

The full Unity run takes about 40 minutes (222 tests, 2026-12-10). Close games and other heavy apps first; with a game running, one snapshot test timed out. Leave the Editor, keyboard and controller alone while it runs; the tests use virtual devices and real input can fail them. Do not edit files under `DriftCircuit/Assets/` during a run.

`check-guids.ps1` needs `uv` and the `unity-csharp-scripting` skill. It ignores the licensed vendor art, which has missing script references of its own.

`website-smoke.ps1` needs the sibling website checkout and its site running (`start.ps1`).

## What the tests cover

| Where | What |
|---|---|
| `Tests/EditMode/` | Rules, circuits, records, item logic, the API client, and online rooms over a stand-in lobby and relay |
| `Tests/PlayMode/TimeTrialPlayTests*.cs` | Driving, races, items and menus with virtual devices, grouped by area |
| `Tests/PlayMode/RaceBugTests.cs` | One regression test for each fixed race fault |
| `Tests/PlayMode/OnlineConnectionTests.cs` | The room client against a stand-in relay on this machine |
| `Tests/PlayMode/RaceSnapshotTests.cs` | Every served circuit as built, and the screens, compared as text |
| `backend/accounts/tests/`, `backend/game/tests/` | API, saves, leaderboard and relay (Django `manage.py test`) |

## Snapshots

Baselines are in `DriftCircuit/Assets/DriftCircuit/Tests/Snapshots~/`. A difference fails the test. If the change is intended, delete the baseline, run the test (it writes a new one and reports a failure once), review the diff, and run again. Baselines whose names contain `-art` depend on the local Synty art and are not committed.

## Writing driving tests

A test that feeds input once per frame must fix the frame length, or it depends on the machine's speed: set `Time.captureDeltaTime = Time.fixedDeltaTime` and reset it to 0 afterwards. For logic that does not need input, set `Physics.simulationMode = SimulationMode.Script` and call `GameApp.StepRace()`.

## Unity rules

- Use the Windows Unity CLI for Editor work, imports and tests.
- The game must also work without the optional licensed Synty art.
- Time-trial record files must not change during other race modes; tests compare them byte for byte.

## API rules

- Restart the API after editing.
- This API and its data are separate from the main game's accounts stack.
- Read the PostgreSQL skills first.
