# Axiom Force: Drift Circuit

A 3D arcade kart racer set in the Axiom Force world of Los Angeles in 2157. Its race loop centers on drifting for boost, choosing shortcuts and timing power-ups. It has 48 circuits: eight Axiom Force circuits in the City and Skyline Cups and a 40-circuit World Tour of real-world cities in eight regional cups; see the [game outline](GAME_OUTLINE.md). There is no story campaign, dialogue or narrative cutscene.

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

### World Tour

The World Tour adds 40 circuits in eight regional cups of five: Europe, North America, South America, Africa, Middle East, South Asia, East Asia and Oceania (for example Monaco, Rio de Janeiro, Cairo, Mumbai, Singapore and Sydney). Open them from the **World Tour** tab in Race Setup and page through the cups with the arrow buttons.

These circuits are generated, not drawn by hand. Each is one row of `WorldCircuits.cs` (city, cup, road style, light and weather, seed); `WorldRouteGenerator.cs` grows a closed lap, a shortcut, four gates, structures and item planes from it. Props are the built-in primitives (the optional Synty art is not used for them), so circuits differ by road shape, colours, water and weather rather than by landmark models. They are layouts inspired by each city, not maps of it. All World Tour circuits are revision 1; changing the generator needs a new revision for every circuit it changes.

Stratos Docks starts on the quay and returns to it after the submerged freight tunnel. Cyan lights mark the water lane and amber marks the pilings branch and tunnel portal. The bridge passes above the dive. The chase cameras apply underwater color individually in Local Split.

Rustrail Junction is the final City Cup circuit. Follow the trestle into the rail cutting before choosing the left-hand switchback or right-hand crossing. From GO, the crossing repeats a 24-second cycle. **OPEN** lasts 12 seconds, **CLOSING** warns for 3 seconds while the lane is still passable, and **CLOSED** lasts through the end of the cycle. Occupancy delays closure. Pausing freezes the timer, Retry opens the crossing for a new attempt, and Reset returns to the last checkpoint without restarting the cycle.

## Play

Open `Assets/DriftCircuit/Scenes/TrackSelect.unity` in Unity and enter Play Mode. The game starts in **Race Setup** with City Cup, Little Tokyo–Skyport, and Time Trial selected. Choose a circuit to see its route map, best lap, best total, and driver credit. Each cup remembers its selection for the session. **Start Race** launches the selected circuit and race type. The dedicated Little Tokyo scene enters the race directly.

- **Time Trial** has one driver and saves personal bests. **Quick Race** has player and rival driver selectors. **Local Split** offers two, three, or four local players, each with a driver selector. Quick Race and Local Split fill a 10-racer field with AI.
- **Settings** holds **Ghost** and **Route Beacon**. When signed in, the game syncs race preferences and personal bests through the racing Django API (`http://127.0.0.1:8001`). Local records are available offline.
- **Sign In** opens Clerk browser authentication. **Online** hosts a room for the selected circuit or joins a four-character room. Type the code or choose its characters with the controller, then select **Use Code** and **Join Room**. The host starts the room race, then guests select **Enter Online Race**. **Leaderboard** shows each track's fastest three-lap totals. It opens on the selected circuit; Previous Track and Next Track change circuit, and Previous and Next turn pages. Times come from signed-in players' time trials and the server does not verify them. It only refuses totals quicker than a kart could drive three laps of that circuit, so a believable made-up time would still be listed. Leaving an online race from Track Select also leaves the room. With Epic installed, rooms need a sign-in (Epic account or guest).
- **Achievements (not yet tested against Epic):** twenty, for laps, wins, drift boosts, power-ups, shortcuts, records, online races and cups; the list is in `docs/EOS_SETUP.md`. Only player one earns them. Progress is kept on this PC and sent to Epic when signed in.
- **Account:** with the Epic Online Services plugin and its settings installed, the **Account** button offers **Sign In With Epic** or **Play As Guest** (tied to this computer; a guest can link an Epic account later), plus sign out and **Delete My Data**. The choice is remembered. Guest sign-in is tested against Epic; Epic account sign-in is not yet. Signed in, time-trial records and the ghost and beacon settings are copied to your Epic cloud storage (upload only: nothing is copied back to a new computer), and totals are sent to Epic leaderboards. The leaderboards must first be created in Epic's portal (`docs/EOS_SETUP.md`); none exist yet. Times are not verified; impossibly quick ones are hidden. Guests appear as "Racer", because Epic returns no name for them. Delete My Data cannot remove achievements or stats.
- **Online rooms with Epic (two players not yet tested):** rooms are Epic lobbies (4-character code, up to 10 players, the host starts) and kart movement goes player to player through Epic's relays, so players do not see each other's IP address. Hosting, finding a room by its code, starting and leaving are tested against Epic with one player. Joining and seeing another kart need a second player and have only run against a stand-in.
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

Results appear when every local player has finished and rank all players and AI racers: finishers by time, then the rest by progress as **Still racing**. A same-step finish shares a place. In Local Split a finished kart parks without contact while the others race on, and every player collects items and shows their own shield. An online result lists only the local player. Retry restarts the whole field. Ghosts, checkpoint deltas, and personal bests are time-trial features.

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

An earlier environment pass moved Cyber Grave's Ridge ramp and Apex Bastion's Outer descent to **revision 2**. The route redesign below replaces both layouts with revision 3. Times and ghosts from each earlier revision stay in their own record files.

### Route redesign

All eight circuits have new layouts, each at least 1.5 times its previous main route and about 1.2–1.3 km per lap, with one branch that rejoins the main route. Race Setup serves the new layout of every circuit. Each keeps its circuit ID and advances its record revision by one: City Cup circuits and Foundry Forge and Spire Outer Hull are revision 2, and Cyber Grave and Apex Bastion are revision 3. Earlier times and ghosts stay under their earlier revisions. The route data in `HarborRoute.cs`, `CityRouteDesigns.cs` and `SkylineRouteDesigns.cs` drives the road, gates, item gates, AI lines, recovery and map. The route preview marks the upper deck wherever roads cross at different heights. The relay checks each guest's supported layout against the room revision. Existing record filenames and cloud document keys include the revision.

Known layout and AI gaps are listed in the [game outline](GAME_OUTLINE.md#known-gaps).

### Run the tests

See [docs/TESTING.md](docs/TESTING.md) for the commands, what each suite covers and the snapshot baselines. The code layout is in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and the main decisions in [docs/adr/](docs/adr/).

## Local setup

Install the official Unity CLI and the Unity Editor version named in `DriftCircuit/ProjectSettings/ProjectVersion.txt` on Windows. Sign in with `unity auth login` and confirm an active Editor license with `unity license status`. Open the project from the repository root:

```powershell
unity open ./DriftCircuit
```

Use the Windows Unity CLI for Editor operations, imports and Unity tests. Unity Package Manager resolves the project's dependencies on first open. The project uses URP, the Input System and Unity Pipeline.

Tripo DCC Bridge 1.0.14 is an optional local Editor plugin. Download the [official Unity Bridge ZIP](https://www.tripo3d.ai/blog/tripo-dcc-bridge-for-unity) and extract its package folder to `DriftCircuit/Packages/com.tripo3d.unitybridge/` if you need it. The directory should directly contain the vendor's `package.json`. Git excludes the vendor files, so each checkout can install the plugin locally. If package resolution fails on a certificate error, see the workspace handoff notes.

Epic Online Services Plugin for Unity 6.3.1 (EOS SDK 1.20.1.2) is a local plugin for the planned Epic Games Store release. It is used for Epic sign-in and achievements (`Runtime/Eos/`). Download `com.playeveryware.eos-6.3.1.tgz` from the [plugin releases](https://github.com/EOS-Contrib/eos_plugin_for_unity/releases/tag/v6.3.1) and extract the contents of its `package/` folder to `DriftCircuit/Packages/com.playeveryware.eos/`. Git excludes the folder. The plugin's notes say v7.0.0 will rename its namespaces, and that Windows games must ship the Visual C++ runtime. Epic's settings files are excluded from Git; follow [docs/EOS_SETUP.md](docs/EOS_SETUP.md) to enter them. Until the Windows settings exist, the plugin's build check makes Windows player builds fail. The plugin is switched on for Android and iOS too, but neither has been compiled or built, and the Android Gradle settings and mobile sign-in setup are not done. The Epic settings are filled in for Windows, macOS, Linux, Android and iOS; only Windows has been run.

The game offers Epic account and device guest sign-in. The [external EOS provider guide](docs/EOS_EXTERNAL_PROVIDERS.md) lists nine disabled providers for future integration and explains how to verify each in the development sandbox.

## Development services

This repository runs on its own. Related repositories are optional: `axiom_force_website` for the player website, and `axiom_force_unity` as the source of the account code in `backend/` (see `backend/README.md`, "Keeping the shared code in step").

Copy `.env.example` to `.env`. Set a unique development database password and a random JWT signing key of at least 32 characters. From the repository root, start the default stack:

```powershell
.\tools\start-api.ps1
```

The script loads `.env` and runs `manage.py serve`; Django does not read the file by itself.

| Service | Address or command |
| --- | --- |
| PostgreSQL | `127.0.0.1:5433`, a separate local database |
| Django API | `http://127.0.0.1:8001/api/health` |
| Race room relay (only without the Epic plugin) | `ws://127.0.0.1:8001/ws/race` |
| Shared player website | [http://localhost:5173](http://localhost:5173), started from the sibling website checkout |
| Backend tests | `backend\.venv\Scripts\python backend\manage.py test` |
| Browser smoke test | `./tools/website-smoke.ps1` |
| Standalone C# tools | `dotnet --info` (local .NET SDK) |

Unity checks the saved session against the racing API on startup and updates Track Select when the check finishes. If the access token has expired, Unity rotates and saves the token pair, then retries the request. When the API is unavailable, time trials, records and preferences still work locally. Set `AXIOM_RACING_API_URL` to point Unity at a different API.

While signed in, a new personal best uploads to the account's `drift_circuit` slot under its circuit and route revision. The API keeps the fastest lap and the fastest total independently and keeps the driver, checkpoints and ghost data from the fastest total. If a record exceeds the API's 256 KiB document limit, Unity uploads it without the ghost poses and keeps the full local replay. Toggling Ghost or Route Beacon uploads the two preferences. Without the Epic plugin, the Online menu uses the racing backend's WebSocket relay to host or join rooms; with it, the relay is not used.

Fresh browser sign-in requires an approval frontend connected to the **racing** API. The shared website started by `../axiom_force_website/start.ps1` shows a Drift Circuit page and proxies `/api/` to the **original game** accounts API. To test fresh racing sign-in locally, use an approval frontend routed to port 8001 and configure the racing API's `FRONTEND_URL` and `CLERK_AUTHORIZED_PARTIES` for that frontend. The racing API and PostgreSQL data remain separate from the original game's services.

## Exports

The targets are Windows, Linux, Web, Android, macOS and iOS. The local `export/export.ps1` script is opt-in and requires an explicit owner request and target. It is excluded from GitHub Actions and regular test runs.

No export has been run with the current setup, so it is unverified. The script builds Linux, Windows, Web and Android; macOS and iOS need a separately approved native Mac workflow. See [export/README.md](export/README.md).

## Repository layout

| Path | Contents |
| --- | --- |
| `DriftCircuit/` | Unity assets, packages and project settings |
| `backend/` | Django API, migrations and tests |
| `tools/` | Asset reference check and the shared website smoke launcher |
| `export/` | Opt-in exporter |
| `AGENTS.md` and agent-specific instructions | Project workflows and rules |
| `docs/` | Project facts, architecture, decisions and testing |

Commit Unity source assets together with their `.meta` files, the package manifests and project settings. Git excludes generated caches, local credentials, build outputs and the local Tripo and Epic plugin downloads.

