# Architecture

State on 2026-12-08, after the restructure. Decisions are recorded in [adr/](adr/).

## Unity assemblies

| Folder under `DriftCircuit/Assets/DriftCircuit/Runtime/` | Assembly | Holds | May use |
|---|---|---|---|
| `Core/` | `DriftCircuit.Core` | Circuits, race rules, drivers, item data, record files | UnityEngine only |
| `Online/` | `DriftCircuit.Online` | Account sign-in session (`RacingApiSession`), save stores and the race room client | Core |
| `Game/` | `DriftCircuit` | Everything that builds or runs the game | Core, Online |

`Eos/` (`DriftCircuit.Eos`, references Core, Online and the EOS plugin) is optional: it compiles only with the plugin installed, implements `IPlatformServices` and `IPlatformCloud` and registers itself. `PlatformRacingSaveStore` in `Online/` uses them for records and leaderboards. Nothing references it. See [adr/0007](adr/0007-eos-identity.md).

Achievements: `Core/Rules/AchievementRules.cs` and `ShortcutTracker.cs` decide, `Core/Records/AchievementStore.cs` remembers, and `Game/Race/AchievementTracker.cs` reports to the platform. See [adr/0006](adr/0006-achievements.md).

## Game assembly

| Folder | Main types |
|---|---|
| `App/` | `GameApp` (the only scene component), `RaceSetup`, `RaceSettings`, `AccountController`, `OnlineRaceController` |
| `Race/` | `RaceSession` (one race), `Racer`, `RaceMode`, `TimeTrialRecorder` |
| `Karts/`, `AI/`, `Items/` | `Kart`, `KartFactory`, ghost; `AiDriver`; item pickups and effects |
| `Track/` | `TrackBuilder` (road, gates, structures), `RouteSampler`, `RailCrossing` |
| `Environment/` | `TrialEnvironment` (road finish, terrain, props), `CircuitAtmosphere` (sky and lights), `TrialScenery`, `SceneryProfile` |
| `Cameras/`, `Input/`, `UI/` | Chase cameras and split screen; actions; `RaceHud`, `MenuFocus`, `RouteMapView`, `UiKit` |

`TrackBuilder`, `TrialEnvironment`, `RaceHud` and `HttpRacingSaveStore` are still partial classes split by file. Their parts share the same materials, widgets or request state, so separating them further would mostly pass that state back and forth.

## Per-circuit settings

`CircuitProfile` (Core) holds what a layout needs: pickups, ribbon straights, rail crossing, water, overcast light and a few road details. `SceneryProfile` (Game) holds each circuit's planting and roadside props. Add settings there rather than testing for a circuit in game code. Two exceptions remain, both for hand-built test layouts: `TrialScenery.BuildSetPieces` and the ridge ramp in `RouteSampler`.

## How a frame runs

`GameApp` passes Unity's callbacks on. `GameApp.Rules` is null exactly when the menu is showing.

- `Update`: online room changes, button presses latched for the next physics step, menu navigation, HUD.
- `FixedUpdate`: `RaceSession.FixedStep`. The order matters: gates and finishes, recoveries, crossing barrier, pickups, item use, driving.
- `LateUpdate`: ghost and cameras.

## Earlier layouts are test tracks

Race Setup serves the redesigned layout of each circuit (`CourseDefinition.AllCircuits`). The earlier layouts (`CourseDefinition.Tokyo`, `Viaduct`, `Docks`, `Rustrail`, `Foundry`, `CyberGrave`, `SpireHull`, `ApexDescent`) are kept for tests (owner decision, 2026-12-08). Players cannot select them.

World Tour circuits have no earlier layout. `WorldCircuits.Specs` lists them, `WorldRouteGenerator.Build` produces each `CourseDefinition` through `CityRouteDesigns.Create`, and `CircuitProfile`, `TrialEnvironment` and `SceneryProfile` read the spec by circuit id (see ADR 0004). `CourseDefinition.Cup` has ten values; Race Setup shows City, Skyline and a World Tour tab that pages the other eight.

Both layouts of a circuit share its ID. Key scenery and lighting on `circuit.Id`, not on the layout object, or the served layout misses it. Structures placed at fixed coordinates (`TrialScenery.BuildSetPieces`, the earlier layouts' landmarks) still apply to the earlier layouts only.

## Race end

`RaceSession.Phase` is the phase of the race as a whole; it is Finished only when every local player has finished. `RaceSession.Rules` is player one's. `RaceResult.Rank` (Core) orders the whole field. Regression tests for the faults fixed after the restructure are in `Tests/PlayMode/RaceBugTests.cs`.

## Backend

Drift Circuit code is in `backend/game/racing/` (trial records and leaderboard floors in `trials.py` and `floors.py`, the race relay in `relay.py` and `rooms.py`); accounts, sign-in and mail code is shared in design with the main game's API but the two services and databases are separate.
