# Axiom Force: Drift Circuit

A 3D arcade kart racer set in the Axiom Force world of Los Angeles in 2157. Its race loop centers on drifting for boost, choosing shortcuts and timing power-ups. The [game outline](GAME_OUTLINE.md) proposes eight circuits across the City and Skyline Cups. There is no story campaign, dialogue or narrative cutscene.

The offline time trial runs for three laps on any of these circuits.

| Circuit | Routes |
| --- | --- |
| Little Tokyo–Skyport | Market streets, an elevated transit bridge, the terminal and a baggage tunnel, with an apron service road |
| Concrete Wards Viaduct | Upper viaduct, drainage switchbacks and a shallow floodway, with a covered service tunnel |
| Stratos Docks | Loading yards, the harbor bridge, a marked water lane and a flooded freight tunnel, with a pilings branch |
| Rustrail Junction | Hillside switchbacks, a trestle and a rail cutting, with a timed crossing |
| Foundry Forge (Skyline Cup) | Furnace yards, a casting bridge, an uphill service cut and a machinery tunnel, with a factory bypass |
| Cyber Grave Circuit (Skyline Cup) | Stacked salvage yards, a banked exposed ridge and a flooded salvage trench, with a ridge ramp |
| Spire Outer Hull (Skyline Cup) | A climbing sweep, an open-air transfer bridge and a transit bore beneath it, with a lower transfer ramp |
| Apex Bastion Descent (Skyline Cup) | A mountainside climb, the fortress ridge and an outer descent through a rock tunnel, with the inner descent |

Stratos Docks starts on the quay and returns to it after the submerged freight tunnel. Cyan lights mark the water lane and amber marks the pilings branch and tunnel portal. The bridge passes above the dive. The chase cameras apply underwater color individually in Local Split.

Rustrail Junction is the final City Cup circuit. Follow the trestle into the rail cutting before choosing the left-hand switchback or right-hand crossing. From GO, the crossing repeats a 24-second cycle. **OPEN** lasts 12 seconds, **CLOSING** warns for 3 seconds while the lane is still passable, and **CLOSED** lasts through the end of the cycle. Occupancy delays closure. Pausing freezes the timer, Retry opens the crossing for a new attempt, and Reset returns to the last checkpoint without restarting the cycle.

## Play

Open `Assets/DriftCircuit/Scenes/TrackSelect.unity` in Unity and enter Play Mode. The game starts in **Race Setup** with City Cup, Little Tokyo–Skyport, and Time Trial selected. Choose a circuit to see its route map, best lap, best total, and driver credit. Each cup remembers its selection for the session. **Start Race** launches the selected circuit and race type. The dedicated Little Tokyo scene enters the race directly.

- **Time Trial** has one driver and saves personal bests. **Quick Race** has player and rival driver selectors. **Local Split** offers two, three, or four local players, each with a driver selector. Quick Race and Local Split fill a 10-racer field with AI.
- **Settings** holds **Ghost** and **Route Beacon**. When signed in, the game syncs race preferences and personal bests through the racing Express API (`http://127.0.0.1:8001`). Local records are available offline.
- **Sign In** opens Clerk browser authentication. **Online** hosts a room for the selected circuit or joins a four-character room. Type the code or choose its characters with the controller, then select **Use Code** and **Join Room**. The host starts the room race, then guests select **Enter Online Race**. **Leaderboard** shows ranks, driver names, and scores with Previous and Next controls when entries span multiple pages.
- Each player's HUD is anchored to their camera viewport. Two players use side-by-side views. Three and four players use a 2×2 grid, with the lower-right quadrant vacant in three-player mode.

The UI uses the Regular and Bold cuts of Chakra Petch by Cadson Demak. The fonts ship with their SIL Open Font License. [Font source](https://github.com/google/fonts/tree/main/ofl/chakrapetch) · [License](DriftCircuit/Assets/DriftCircuit/Resources/Fonts/OFL.txt)

Little Tokyo–Skyport and Concrete Wards Viaduct Quick Races use a seeded random item pool across three `ITEM GATE` planes per circuit, weighted toward `Relay Boost` and `Slipstream Link` when trailing. Stratos Docks keeps six named item gates. Rustrail Junction Quick Race is item-free. The Docks rival follows the main route. On Rustrail, the rival decides once per approach before the fork. It takes the crossing when the scheduled opening leaves enough time to clear the whole kart at 6 m/s plus a one-second margin and the player is clear of the crossing approach. A rival delayed after committing waits behind a closed barrier without triggering stuck recovery. If the normal reset spot is occupied, the kart tries either side and waits if both are occupied. The race clock and completed checkpoints carry through a reset.

| Action | Keyboard | Gamepad |
| --- | --- | --- |
| Steer | A / D or left / right arrow | Left stick |
| Accelerate | W or up arrow | Right trigger |
| Brake / reverse | S or down arrow | Left trigger |
| Drift | Space | Right shoulder |
| Use held item | E | West face button (X / Square) |
| Reset | R | Y |
| Pause / resume | Escape | Start |
| Move menu selection | Arrow keys | D-pad or left stick |
| Confirm menu selection | Enter | A |
| Close dialog / resume from pause | Escape | B |

In Local Split, P1 uses WASD or the gamepad. The other local slots use the keyboard.

| Slot | Steer | Accelerate / brake | Drift | Item | Reset |
| --- | --- | --- | --- | --- | --- |
| P2 | Left / right arrow | Up / down arrow | Right Shift | Slash | Backspace |
| P3 | J / L | I / K | U | O | P |
| P4 | Numpad 4 / 6 | Numpad 8 / 5 | Numpad 0 | Numpad Enter | Numpad Period |

Hold drift around a turn for half a second while moving forward, then release to use a one-second boost. Drive through the highlighted gates in order. Reset returns the kart to the last valid checkpoint while the clock keeps running. Pause initially focuses **Resume**. Results initially focus **Retry**, which starts another attempt on the same circuit. **Track Select** returns to your Race Setup from either screen. Mouse clicks also work on menu buttons.

In **Stratos Docks Quick Race**, each kart holds one item: **Relay Boost**, **Flux Ribbon**, **Pulse Shield**, **Signal Tap**, or **Slipstream Link**. Press E or the gamepad's west face button to use it. Relay gates sit on the quay straight and the harbor bridge. Shield and Ribbon are on the bridge, and Signal Tap and Slipstream Link are on the quay. Each labelled, non-solid gate grants an item once per kart per valid lap. A full slot preserves its item and spends that gate's allowance. Invalid use keeps the item.

Signal Tap fires a visible 48 m/s straight-ahead pulse with no tracking up to 45 metres. The first grounded opponent it reaches suffers one second of reduced forward acceleration (`5.5 m/s²` instead of `13 m/s²`), followed by 1.5 seconds of immunity; steering, braking, and active boost remain available, and Pulse Shield absorbs the hit. Slipstream Link opens a four-second link window that grants draft assist (`30 m/s` target speed, `21 m/s²` acceleration) while holding a grounded, non-braking line `3–28` metres behind the opponent within `±2.2` metres laterally and `20°` of heading; leaving the draft cone immediately drops the assist.

Relay Boost retains its one-second, 34 m/s boost and requires grounded forward movement above 4 m/s without braking. Ribbon has the same movement requirement, plus alignment within 5° on a shared straight. On Docks, use the quay straight or the level part of the bridge. Drops require the whole patch to stay 12 metres clear of checkpoints, grids and recovery positions. The striped 3×4-metre patch lands 3.8 metres behind, arms after 0.4 seconds and expires after six seconds. Each kart owns at most one live patch and is immune to its own. A grounded opponent crossing it loses lateral grip for one second, including during drift. Steering, braking and boost remain available. Grip recovery grants 1.5 seconds of immunity. Each patch can affect an opponent only once, including contacts made during immunity.

Shield can activate while stationary or braking. Its cyan outline lasts three seconds and absorbs one ribbon hit, then grants 1.5 seconds of immunity. It does not cure grip loss already in progress; trying another Shield while protected keeps the held item. The HUD separates the item/binding, active boost, Shield, grip loss and immunity timers, with a one-second incoming-ribbon warning. Pause freezes every timer. Recovery preserves inventory and pickup history, clears active effects and owned patches, and grants 1.5 seconds of immunity; Retry and Track Select clear all item state.

The rival retains its clear-straight Relay policy. It uses Shield for a predicted opposing ribbon contact within one second, and drops Ribbon only for an eligible, unprotected player 8–30 metres behind whose velocity predicts contact 0.4–1.5 seconds later. It retains items when those conditions fail, so an unaided rival can keep a Shield through the finish. Rustrail Quick Race and every time trial remain item-free.

Results show the total, all three lap splits and any new personal bests. Only a completed run can set a record. The fastest lap can come from a different run than the fastest total. Records are saved locally in `time-trial-records` under Unity's persistent data directory.

The ghost replays the fastest completed run on the chosen circuit. It appears by default when a record exists. Settings remembers the Ghost toggle. Checkpoint deltas compare elapsed time against the same lap and checkpoint in the saved run, even when the ghost is hidden. Negative deltas mean you are ahead.

Quick Race results appear when you finish. An unfinished rival is listed second as **Still racing**, and a same-step finish shares first place. Retry restarts both karts. Ghosts, checkpoint deltas, and personal bests are time-trial features.

AI racers make physical contact with one another. They slow for traffic ahead and check active karts before recovering to a checkpoint. Player-to-AI contact is handled by the primary rival.

### Optional Synty visuals

With the Synty Student & Educator bundle imported under `DriftCircuit/Assets/SyntyStudios/`, exit Play Mode and choose **Drift Circuit → Build Local Synty Visuals**. Unity resolves the exact prefab names below inside their pack's `Prefabs/` folder. The command reports missing or ambiguous selections together and publishes a replacement catalog only after all render-only assets are ready. It can be run again after reimporting the bundle.

The generated URP materials and prefabs live under `DriftCircuit/Assets/DriftCircuitLocal/`. Keep both that folder and the licensed vendor folder local. A checkout without the catalog still builds the sky, terrain, harbor water, and textured roads with project materials. It uses simple models for the vehicles and landmarks. Local players, rivals, and remote racers share the vehicle setup.

| Driver | Synty pack | Prefab |
| --- | --- | --- |
| Baseline and Cyber Shogun | Polygon Prototype | `SM_Veh_Car_Sports_01` |
| Surya Prime | Polygon City | `SM_Veh_Car_Muscle_01` |
| Oceanus | Polygon City | `SM_Veh_Car_Sedan_01` |
| Mirage Blade | Polygon City | `SM_Veh_Car_Small_01` |
| Apex Titan | Polygon City | `SM_Veh_Car_Van_01` |
| Aura Phoenicia | Polygon City | `SM_Veh_Car_Medium_01` |

| Circuit | Scenery prefabs |
| --- | --- |
| Little Tokyo–Skyport | City `SM_Bld_OfficeOld_Small_01`, `SM_Bld_OfficeOld_Small_Roof_01`, `SM_Bld_Shop_03`, `SM_Bld_Shop_Cover_03` |
| Concrete Wards Viaduct | City `SM_Env_Bridge_Underside_01`, `SM_Env_Bridge_Support_01`, `SM_Env_Bridge_Pillar_01` |
| Stratos Docks | City bridge parts, `SM_Env_Street_Divider_01`, `SM_Env_WaterEdge_Straight_01` and `SM_Prop_Pallet_01`, plus Prototype `SM_Prop_Crate_03` |
| Rustrail Junction | City `SM_Prop_Pipe_Preset_03`, `SM_Prop_Vents_Exhaust_01`, plus Prototype `SM_Prop_Crate_03` |
| Foundry Forge | Prototype `SM_Buildings_WallWindowDouble_5x3_01` and the City pipe and vent |
| Cyber Grave | City `SM_Prop_Roof_Aircon_03`, `SM_Prop_Trashbin_02` |
| Spire Hull | City `SM_Bld_OfficeOld_Large_Base_01`, `SM_Bld_OfficeOld_Large_Floor_01`, `SM_Bld_OfficeOld_Large_Roof_01` |
| Apex Bastion Descent | Knights `SM_Bld_Castle_Tower_03`, `SM_Bld_Castle_Wall_01` |

| New catalog use | Pack | Prefabs |
| --- | --- | --- |
| Cargo yard patches and city walkways | Polygon City | `SM_Env_Road_Patch_01`, `SM_Env_Sidewalk_Straight_01`, `SM_Env_Sidewalk_Gutter_01` |
| Clouds and roadside planting | Polygon Prototype | `SM_Generic_Cloud_02`, `SM_Prop_Tree_Round_01`, `SM_Prop_Tree_Pine_01`, `SM_Generic_Grass_Patch_01`, `SM_Prop_Tree_Bush_01` |
| Upland trees, hills, rock, and retaining walls | Polygon Knights | `SM_Env_Tree_02`, `SM_Env_GroundMound_01`, `SM_Env_RockPile_01`, `SM_Bld_Rockwall_Straight_01` |

### Circuit environments

| Circuit | Race environment |
| --- | --- |
| Little Tokyo–Skyport | Afternoon light, planted market streets, and terminal buildings |
| Concrete Wards Viaduct | Overcast light, concrete decks, embankments, and a lit service tunnel |
| Stratos Docks | Coastal haze, animated harbor water, quay walls, and cargo yards |
| Rustrail Junction | Late-afternoon light, scrub, gravel shoulders, and a timed crossing |
| Foundry Forge | Warm dusk, factory facades, concrete, and pipework |
| Cyber Grave Circuit | Cool twilight, rocky surroundings, salvage, and the banked Ridge ramp |
| Spire Outer Hull | Early-morning light, raised road decks, planting, and office towers |
| Apex Bastion Descent | Upland daylight, grassy slopes, stone walls, and a longer Outer descent |

Road texture UVs follow the sampled road distance. The race builds the shoulders, curbs, reflectors, and route markings from the same banked edges. It shares the sky and lighting across every split-screen camera and restores the menu settings on return to Track Select. The service tunnel roof keeps its original collision box for driving and camera obstruction.

The environment overhaul moved Cyber Grave's Ridge ramp and Apex Bastion's Outer descent to **revision 2**. The route redesign below replaces both layouts with revision 3. Times and ghosts from each earlier revision stay in their own record files.

Chase-camera contact sheets, the four-player Docks capture, and the collider and render comparisons are saved locally under `.validation/environment-overhaul/`.

### Route redesign

All eight circuits have new layouts, each at least 1.5 times its previous main route and about 1.2–1.3 km per lap, with one branch that rejoins the main route. Race Setup serves the new layout of every circuit. Each keeps its circuit ID and advances its record revision by one: City Cup circuits and Foundry Forge and Spire Outer Hull are revision 2, and Cyber Grave and Apex Bastion are revision 3. Earlier times and ghosts stay under their earlier revisions. The route data in `HarborRoute.cs`, `CityRouteDesigns.cs` and `SkylineRouteDesigns.cs` drives the road, gates, item gates, AI lines, recovery and map. The route preview marks the upper deck wherever roads cross at different heights. The relay checks each guest's supported layout against the room revision. Existing record filenames and cloud document keys include the revision.

Every main route completed three clean laps in the fixed-step virtual gamepad probe, with laps of 76–85 s. Each branch merged without a reset, and nine AI rivals finished on every circuit. The final Unity run covered 157 Edit Mode and Play Mode tests, and all passed after the two retained revision 2 Skyline tests were changed to start those layouts directly.

[Local route captures and verification](.validation/route-redesign/)

#### Route redesign follow-ups

These are known gaps to come back to. None of them blocks a race.

- **Apex Bastion AI recovery.** All nine rivals finish, but recoveries are uneven: one rival needs 7, and the slowest takes 353 s. Find where they leave the road and ease that section or the AI line.
- **Spire Outer Hull climb.** The new climbing sweep still has a small right-left flick at sketch station 5 (`140, 14, -35` in `SkylineRouteDesigns.CreateSpireHull`). Moving it east (x ≈ 150) should remove it; rerun the driving probes afterwards.
- **Per-circuit dressing and lighting.** `TrialScenery.Landscape` and `BuildSetPieces` and `TrialEnvironment`'s Viaduct lighting compare against the earlier layout objects. The redesigned layouts therefore get generic landscape dressing, and the redesigned Concrete Wards Viaduct loses its night lighting. Key these checks on the circuit ID instead.
- **Skyline driving tests.** The Skyline Cup driving, branch and AI checks exist only as `.validation/route-redesign/` probe scripts. Add Play Mode tests like the Stratos Docks driving gate.

### Run the Unity tests

With the project open in the licensed Windows Editor, run these commands from the repository root. Poll the second command until the run finishes.

```powershell
unity command --project-path ./DriftCircuit test run --mode all --async-tests true --timeout 1800
unity command --project-path ./DriftCircuit test status
```

The Play Mode suite uses virtual keyboard, gamepad and mouse input. It drives the City Cup time trials and the two revised Skyline Cup circuits through the main route, shortcut, and main route over three laps. It also checks Race Setup actions, controller reachability, mouse selection, modal focus, delayed account and leaderboard responses, and keyboard and controller room-code entry. The Docks time trial requires at least 22 m/s on the waterfront and compares the yard and quay times from Quay Approach to Finish. Rustrail tests cover the crossing schedule, the branch barrier, checkpoint recovery, the timed route comparison, and ghost playback after Retry.

The Race Setup redesign was checked in the Windows Unity Editor at 1280×720, 1280×800, 1920×1080, and 2560×1080 with one to four players. Checks covered text and panel bounds, directional navigation, and a four-player HUD that resized during an active race. The local evidence folder has Race Setup, four-player HUD, pause, and results captures at each size. [Layout checks](.validation/drift-circuit-ui/layout-checks.txt) · [Captures](.validation/drift-circuit-ui/)

The final D: Editor run passed **118 Edit Mode and 35 Play Mode tests**, with zero new Console errors or warnings. The AI contact regression passed. Cyber Grave also passed its shortcut timing assertion at 14.52 s versus 14.98 s and 14.94 s on the main route. [Test results](.validation/drift-circuit-ui/final-tests.json) · [Console](.validation/drift-circuit-ui/final-console.json)

Rustrail Quick Race tests cover scheduled route decisions, both committed routes, approach occupancy, closure deferral with either kart or both, delayed entry, recovery before the fork, pause, Retry, and return to Track Select. A virtual gamepad drives both player routes and compares all four seeded record files byte for byte and checks the Ghost preference. A separate run requires the rival to finish three laps within 200 seconds with zero recoveries and no player driving input.

Docks Quick Race tests cover the shared GO step, physical contact, pause, occupied and stuck recovery, both finish orders, a shared first, Retry, and return to Track Select. A virtual gamepad drives the player through the yard, quay, and yard and compares all four seeded time-trial record files byte for byte. A separate run checks that the rival completes three loading-yard laps within 175 seconds with zero recoveries while the player provides no driving input.

The environment overhaul passed **108 Edit Mode and 30 Play Mode tests**. The final Unity Console check found zero errors or warnings. The two revision 2 routes completed their controller and AI runs. A bundle-free checkout completed the three-lap Docks run and replayed its ghost. Local evidence is in `.validation/environment-overhaul/`.

The earlier Synty visual pass passed **108 Edit Mode and 28 Play Mode tests**, plus **183 backend tests**. A checkout without the bundle or catalog passed the driving and recovery smoke test. That Unity Console check found zero new errors or warnings. Local evidence is in `.validation/synty-visuals/`.

The final Skyline Cup and Browser Sign-In Windows Unity CLI run passed **103 Edit Mode cases and 27 Play Mode tests** (`130/130` combined, `700.25s`), with zero new Console errors or warnings (cursors 201–244). Backend tests passed 182/182. Evidence is saved locally in `.validation/skyline-auth/`.

The earlier City Cup Quick Races, Route Beacon, ItemPool, and Racing API Client Windows Unity CLI run passed **102 Edit Mode cases and 26 Play Mode tests** (`128/128` combined, `696.12s`), with zero Console errors or warnings. The Docks gamepad completed yard, quay, and yard in 142.02 seconds, collecting 15 items and using 15 across all five item types. The unaided rival finished in 141.60 seconds with zero recoveries, collecting 2 items, using 1, and reaching 34.00 m/s under boost. Rustrail Quick Race retained a 172.04-second gamepad finish. Evidence is saved locally in `.validation/city-cup-api/`.

The earlier Signal Tap and Slipstream Link Windows Unity CLI run passed **99 Edit Mode cases and 25 Play Mode tests** (`124/124` combined, `694.8s`), with zero new Console errors or warnings (cursors 208–233). The Docks gamepad completed yard, quay, and yard in 142.54 seconds, collecting 15 items and using 15 across all five item types. The unaided rival finished in 141.60 seconds with zero recoveries, collecting 2 items, using 1, reaching 34.00 m/s under boost, and retaining Pulse Shield without an incoming threat. Both Quick Races preserved all four seeded record files byte for byte and the Ghost preference. Rustrail Quick Race retained a 171.96-second gamepad finish. Backend tests passed 182/182. Evidence is saved locally in `.validation/signal-slipstream/`.

The earlier Flux Ribbon and Pulse Shield Windows Unity CLI run passed **92 Edit Mode cases and 24 Play Mode tests** (`116/116` combined, `690.99s`), with zero new Console errors or warnings (cursors 149–174). The Docks gamepad completed yard, quay, and yard in 141.96 seconds, collecting 9 items and using 9 across all three item types. The unaided rival finished in 141.60 seconds with zero recoveries, collecting 2 items, using 1, reaching 34.00 m/s under boost, and retaining Pulse Shield without an incoming threat. Both Quick Races preserved all four seeded record files byte for byte and the Ghost preference. Rustrail Quick Race retained a 171.94-second gamepad finish. Backend tests passed 182/182. Staged tests and 1280×720 captures in `.validation/flux-shield/` cover swept ribbon arming/expiry, placement limits, grip loss with preserved steering/braking/boost, shield absorption and immunity, rival threat prediction and rejection/retention, pause/recovery/Retry cleanup, and HUD timers. The static scan retains only the four previously documented DefaultVolumeProfile.asset references.

The earlier Relay Boost Windows Unity CLI run passed **38 Edit Mode cases and 22 Play Mode tests**, with zero new Console errors or warnings (cursors 39–64). The Docks gamepad completed yard, quay, and yard in 142.40 seconds, collecting four items and using three. The unaided rival finished in 134.24 seconds with zero recoveries, collecting and using six items and reaching 34 m/s under boost. Both Quick Races preserved all four seeded record files byte for byte and the Ghost preference. Rustrail Quick Race retained a 171.96-second gamepad finish and a 150.34-second unaided rival finish. Backend tests passed 182/182. Relay Boost tests cover swept direction and width/height limits, fast passage, per-lap and independent allowances, full slots, recovery/Retry, one-shot keyboard/gamepad input, phase suppression, same-step pickup/use, shared drift/item duration, braking, rival eligibility and sustained acceleration. Pickup and HUD captures, isolated EGM review, and full results are saved locally in `.validation/relay-boost/`. The static scan retains only the four previously documented DefaultVolumeProfile.asset references.

The earlier Rustrail time-trial milestone passed 9 Edit Mode and 9 Play Mode tests with zero new Console errors or warnings. Rustrail's virtual gamepad run finished in 171.72 seconds. From Crossing Approach to Finish, the crossing took 15.40 seconds and each switchback took 20.74 seconds. Chase captures showed the advance signal from 34 metres before the fork at 43 km/h, a pass through the crossing during CLOSING, and an open switchback with the barrier down. Retry replayed the saved Rustrail ghost. The other three record files matched their starting contents.

## Local setup

Install the official Unity CLI and the Unity Editor version named in `DriftCircuit/ProjectSettings/ProjectVersion.txt` on Windows. Sign in with `unity auth login` and confirm an active Editor license with `unity license status`. Open the project from the repository root:

```powershell
unity open ./DriftCircuit
```

Use the Windows Unity CLI for Editor operations, imports and Unity tests. Unity Package Manager resolves the project's dependencies on first open. The project uses URP, the Input System and Unity Pipeline. The manifest also includes Unity Analytics, Cloud Diagnostics and Push Notifications.

Tripo DCC Bridge 1.0.14 is an optional local Editor plugin. Download the [official Unity Bridge ZIP](https://www.tripo3d.ai/blog/tripo-dcc-bridge-for-unity) and extract its package folder to `DriftCircuit/Packages/com.tripo3d.unitybridge/` if you need it. The directory should directly contain the vendor's `package.json`. Git excludes the vendor files, so each checkout can install the plugin locally. See [HANDOFF.md](../HANDOFF.md#drift-circuit) for the Windows certificate workaround if package resolution fails.

## Development services

Copy `.env.example` to `.env`. Set a unique development database password and a random JWT signing key of at least 32 characters. From the repository root, start the default stack:

```powershell
docker compose up -d --wait db backend
```

| Service | Address or command |
| --- | --- |
| PostgreSQL | `127.0.0.1:5433`, with a separate Compose data volume |
| Express API | `http://127.0.0.1:8001/api/health` |
| Race room relay | `ws://127.0.0.1:8001/ws/race` |
| Shared player website | [http://localhost:5173](http://localhost:5173), started from the sibling website checkout |
| Backend tests | `docker compose exec -T backend npm test` |
| Browser smoke test | `./tools/website-smoke.ps1` |
| Standalone C# tools | `docker compose run --rm csharp --info` |
| Python and FFmpeg | Opt-in `cutscene` service |

Unity checks the saved session against the racing API on startup and updates Track Select when the check finishes. If the access token has expired, Unity rotates and saves the token pair, then retries the request. When the API is unavailable, time trials, records and preferences still work locally. Set `AXIOM_RACING_API_URL` to point Unity at a different API.

While signed in, a new personal best uploads to the account's `drift_circuit` slot under its circuit and route revision. The API keeps the fastest lap and the fastest total independently and keeps the driver, checkpoints and ghost data from the fastest total. If a record exceeds the API's 256 KiB document limit, Unity uploads it without the ghost poses and keeps the full local replay. Toggling Ghost or Route Beacon uploads the two preferences. The Online menu uses the racing backend's WebSocket relay to host or join rooms.

Fresh browser sign-in requires an approval frontend connected to the **racing** API. The shared website started by `../axiom_force_website/start.ps1` serves the Drift Circuit outline and proxies `/api/` to the **original game** accounts API. To test fresh racing sign-in locally, use an approval frontend routed to port 8001 and configure the racing API's `FRONTEND_URL` and `CLERK_AUTHORIZED_PARTIES` for that frontend. The racing API and PostgreSQL data remain separate from the original game's services.

## Exports

The targets are Windows, Linux, Web, Android, macOS and iOS. The local Docker export service is opt-in and requires an explicit owner request and target. It is excluded from GitHub Actions and regular test runs.

The export setup still needs a working official Unity image pull, a supported Linux host with a reachable floating license server, a matching Unity project version and target build profiles. The official Linux container excludes iOS, which needs a separately approved native Mac workflow. See [export/README.md](export/README.md) for target details.

## Repository layout

| Path | Contents |
| --- | --- |
| `DriftCircuit/` | Unity assets, packages and project settings |
| `backend/` | Express API, SQL migrations and tests |
| `tools/` | Shared website smoke launcher and media tooling |
| `unity/` and `export/` | Headless Editor image recipe and opt-in exporter |
| `AGENTS.md` and agent-specific instructions | Project workflows and rules |
| `HANDOFF.md` and `MEMORY.MD` | Current setup and decisions |

Commit Unity source assets together with their `.meta` files, the package manifests and project settings. Git excludes generated caches, local credentials, build outputs and the local Tripo download. The Docker build contexts each include only the inputs needed by that image.

