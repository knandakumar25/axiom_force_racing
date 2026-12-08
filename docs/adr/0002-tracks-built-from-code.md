# 0002. Circuits are C# data, built at run time

Status: accepted, 2026-12-08 (records an existing choice).

## Context

Circuits are lists of stations, gates and sections in C#. The track, terrain and scenery are generated when a race starts; the scenes are nearly empty.

## Decision

Keep circuit data in C#. Settings that differ between layouts are listed in `CircuitProfile` (behaviour) and `SceneryProfile` (looks) instead of being decided by comparisons spread through the game code.

## Alternatives

- ScriptableObject assets: editable in the Inspector, but moving the numbers risks changing them, and records are tied to exact geometry. Not asked for.
- Hand-built scenes: eight large scenes to keep in step with the AI lines, gates and map.

## Consequences

- Snapshot tests can compare every built circuit as text.
- Changing a layout means editing code and raising that circuit's revision, so old times are not compared with new ones.
