# Axiom Force: Drift Circuit

An original 3D arcade kart racer set in Los Angeles in 2157. The Axiom Force setting supplies the drivers and racing locations. There is no story campaign, dialogue or cutscene.

This outline describes the game as built (2026-12-08). Controls and exact item numbers are in [README.md](README.md); how the code is arranged is in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## The race

Choose a driver, race three laps through the gates in order, drift to earn a boost, and decide when to use a pickup or take the branch. A reset returns the kart to its last valid gate while the clock runs.

| Mode | Players | Computer racers | Items | Records |
|---|---|---|---|---|
| Time Trial | 1 | none | none | personal best lap, best total and ghost |
| Quick Race | 1 | fills a field of 10 | on circuits with item gates | none |
| Local Split | 2 to 4 on one screen | fills a field of 10 | on circuits with item gates | none |
| Online room | one per machine | none | none | none |

Signed-in players sync records and preferences. Each circuit has a leaderboard of best three-lap totals, which the server does not verify beyond refusing totals too quick to be possible.

## Circuits

Each cup has four circuits (World Tour cups have five). Each circuit has one branch that rejoins the main route.

| Cup | Circuit | Driving challenge | Branch | Items |
|---|---|---|---|---|
| City Cup | **Little Tokyo–Skyport** | Tight market turns open into broad Skyport lanes, with a transit bridge and baggage tunnel. | Apron service road | yes |
| City Cup | **Concrete Wards Viaduct** | Linked bends on and under elevated roads test drift transitions, with a shallow floodway. | Covered service tunnel | yes |
| City Cup | **Stratos Docks** | Waterfront straights and loading yards, the harbor bridge and a flooded freight tunnel. | Harbor pilings | yes, fixed items |
| City Cup | **Rustrail Junction** | Sweeping rail-yard corners give way to hillside switchbacks and a rail cutting. | Timed rail crossing | no |
| Skyline Cup | **Foundry Forge** | Banked factory turns, a casting bridge and a machinery tunnel. | Factory bypass | no |
| Skyline Cup | **Cyber Grave Circuit** | A winding salvage yard with an exposed ridge and a flooded trench. | Ridge ramp | yes |
| Skyline Cup | **Spire Outer Hull** | A climbing sweep, an open-air transfer bridge and a transit bore. | Lower transfer ramp | yes |
| Skyline Cup | **Apex Bastion Descent** | A fortress climb leads to a long descent through a rock tunnel. | Inner descent | yes |

### World Tour cups

Forty generated circuits, five per cup; each has a shortcut that rejoins the main road, four timed gates and item planes. Road style sets the shape and structures; the circuit's mood sets the light.

| Cup | Circuits (road style) |
|---|---|
| Europe | Monaco Harbour Hairpins (harbour), Amalfi Coast Road (coastal), Eifel Forest Ring (mountain), Lisbon Tram Hills (hillside), Edinburgh Old Town Run (hillside) |
| North America | New York Avenue Grid (grid), Pacific Coast Highway (coastal), Mexico City Zocalo (grid), Vancouver Seawall (harbour), Chicago Riverwalk (riverside) |
| South America | Rio Corcovado Descent (hillside), Buenos Aires Costanera (riverside), Cartagena Walled City (coastal), Lima Cliff Road (coastal), Santiago Andes Pass (mountain) |
| Africa | Cairo Pyramid Road (desert), Cape Town Chapman's Drive (coastal), Marrakech Medina Loop (desert), Lagos Lagoon Bridges (canal), Nairobi Savanna Run (plateau) |
| Middle East | Dubai Marina Night (grid), Istanbul Bosphorus Dash (canal), Doha Corniche (harbour), Petra Canyon Run (desert), Tashkent Silk Road (plateau) |
| South Asia | Mumbai Marine Drive (coastal), Delhi Lutyens Circuit (grid), Colombo Galle Face (harbour), Kathmandu Valley Climb (mountain), Dhaka River Ghats (riverside) |
| East Asia | Singapore Marina Bay (harbour), Seoul Han River (riverside), Shanghai Bund Night (grid), Bangkok Canal Rush (canal), Hanoi Lake Loop (canal) |
| Oceania | Sydney Harbour Bridge (harbour), Auckland Volcano Rim (island), Reykjavik Lava Fields (plateau), Honolulu Diamond Head (island), Hobart Mount Wellington (mountain) |

The shared website lists these names; change `axiom_force_website/src/pages/Games.jsx` with them.

## Drivers

Six operatives, each with its own top speed, acceleration, handling, drift charge and vehicle shape: Cyber Shogun, Surya Prime, Oceanus, Mirage Blade, Apex Titan and Aura Phoenicia. Their numbers are in `DriverProfile.cs`.

## Items

Each kart holds one item and uses it with one button. Item gates do not block the road.

| Item | Effect | Counterplay or tradeoff |
|---|---|---|
| **Relay Boost** | A short burst of speed. | Needs forward movement without braking. |
| **Pulse Shield** | Absorbs one disruption within a short window. | It runs out if nothing hits. |
| **Flux Ribbon** | Leaves a marked patch that briefly reduces grip. | Steer round it or shield. It expires quickly. |
| **Signal Tap** | A visible pulse straight ahead that slows the first rival it reaches. | No tracking. Change lane or shield. |
| **Slipstream Link** | Helps a kart close the gap while it holds a line behind a rival. | Pauses when the driver leaves the draft and resumes if they re-enter within its fixed 4 s window. |
| **Route Beacon** | Highlights the branch and its entry. | Information only. |

Stratos Docks grants a fixed item at each gate. The other circuits with items draw from a shuffled pool. When the shared bag refills it adds extra Relay Boost and Slipstream Link entries, which every kart can draw; "trailing" in the code means behind the first rival or player 2, not behind the field.

## Not built

- No sound or music.
- No export has been made or tested for any platform (targets: Windows, Linux, Web, Android, macOS, iOS).
- Vehicles and scenery use project shapes, or the owner's local Synty art when present.

## Known gaps

- **Apex Bastion computer racers** finish, but recover unevenly; one needed seven resets in the last measured run.
- **Spire Outer Hull** has a small right-left flick on its climb (sketch station 5 in `SkylineRouteDesigns.CreateSpireHull`).
- The automated driving tests do not drive every served layout.
