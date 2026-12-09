# 0004. World Tour circuits are generated from a spec table

Status: accepted, 2026-12-09.

## Context

The owner asked for 40 to 50 circuits, with cities beyond those in the main game. The eight existing circuits are hand-authored sketches of about 29 stations each, tuned and tested one by one. Forty more of those is not realistic.

## Decision

- List each new circuit as one row in `WorldCircuits.Specs`: id, name, city, cup, road style, mood (light and weather) and seed.
- `WorldRouteGenerator` builds the lap from the row: a closed outline around the origin, shaped by seeded harmonics so it cannot cross itself, pinned to a circle at the start line. It then adds a shortcut chord that is pushed clear of the main road, four gates outside the skipped span, structures by style, and item planes. The result goes through the existing `CityRouteDesigns.Create`, so the track builder, AI and records are unchanged.
- The generator owns its random numbers (`SplitMix64`) so a seed gives the same road on every platform and Unity version.
- Every World Tour circuit has revision 1 (`WorldCircuits.Revision`). Any change to the generator that changes a road needs a new revision for the circuits it changes.

## Alternatives

- Hand-author 40 sketches: most accurate to each city, but weeks of tuning, and each needs its own tests.
- Import real map data: needs a new data source and licence, and real streets are not drivable as a kart circuit without heavy editing.

## Consequences

- Circuits are inspired by their city, not maps of it, and look alike within a road style apart from shape, light and ground colour.
- `WorldCircuitTests` checks every road (closed, non-crossing, bend and slope limits, a real shortcut, gate placement, determinism). `WorldCircuitDataIsUnchanged` pins a checksum of each road, so an accidental generator change fails a test.
- Scene snapshots cover the eight Axiom Force circuits and the first circuit of each road style, not all 48.
- Leaderboard floors in `backend/game/racing/floors.py` are copied from the output of `LeaderboardFloorTests` and must be regenerated whenever a road changes.
