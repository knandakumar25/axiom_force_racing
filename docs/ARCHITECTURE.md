# Architecture

State on 2026-12-08, during the restructure.

## Unity assemblies

| Folder under `DriftCircuit/Assets/DriftCircuit/Runtime/` | Assembly | Holds | May use |
|---|---|---|---|
| `Core/` | `DriftCircuit.Core` | Circuits, race rules, drivers, item data, record files | UnityEngine only |
| `Online/` | `DriftCircuit.Online` | Account save stores and the race room client | Core |
| `Game/` | `DriftCircuit` | Everything that builds or runs the game | Core, Online |

## Game assembly

| Folder | Main types |
|---|---|
| `App/` | `GameApp` (the only scene component), `RaceSetup`, `RaceSettings`, `AccountController`, `OnlineRaceController` |
| `Race/` | `RaceSession` (one race), `Racer`, `RaceMode`, `TimeTrialRecorder` |
| `Karts/`, `AI/`, `Items/` | `Kart`, `KartFactory`, ghost; `AiDriver`; item pickups and effects |
| `Track/`, `Environment/` | `TrackBuilder`, `RailCrossing`; lighting, terrain, road look, scenery |
| `Cameras/`, `Input/`, `UI/` | Chase cameras and split screen; actions; `RaceHud` |

`TrackBuilder`, `TrialEnvironment`, `RaceHud` and `HttpRacingSaveStore` are partial classes split by file into responsibilities; they are still single classes.

## How a frame runs

`GameApp` passes Unity's callbacks on. `GameApp.Rules` is null exactly when the menu is showing.

- `Update`: relay messages, button presses latched for the next physics step, menu navigation, HUD.
- `FixedUpdate`: `RaceSession.FixedStep`. The order matters: gates and finishes, recoveries, crossing barrier, pickups, item use, driving.
- `LateUpdate`: ghost and cameras.

## Known faults kept on purpose

The restructure changes no behaviour. Faults are marked `// KNOWN BUG n` in the code and are fixed afterwards, each with a test.

## Backend

Drift Circuit code is in `backend/src/lib/racing/`; accounts, sign-in and mail code is shared in design with the main game's API but the two services and databases are separate.
