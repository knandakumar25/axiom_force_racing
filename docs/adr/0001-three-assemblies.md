# 0001. Three runtime assemblies

Status: accepted, 2026-12-08.

## Context

All runtime code was one assembly, so nothing stopped rules or data from reaching into scene code, and one change recompiled everything.

## Decision

Split by what a file is allowed to depend on: `DriftCircuit.Core` (rules, circuits, drivers, item data, records), `DriftCircuit.Online` (account stores and the room client; uses Core), and `DriftCircuit` (the game; uses both). Types stay `internal` and are shared with `InternalsVisibleTo`.

## Alternatives

- Keep one assembly: no enforced direction.
- One assembly per game folder: the folders call each other in both directions, which would need new interfaces for no gain.

## Consequences

- A rule in Core cannot use a Game type. Data that needs one, such as scenery placements, lives in Game.
- A new test or editor assembly must be added to each `AssemblyInfo.cs`.
