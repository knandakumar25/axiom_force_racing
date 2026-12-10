# 0006. Achievements are judged in the game and remembered locally

Status: accepted, 2026-12-10.

## Context

The owner chose twenty achievements for the Epic Games Store release and later wants saves and multiplayer on EOS too. Some awards need history ("win every circuit of a cup") that the game did not keep.

## Decision

- Pure rules in `Core/Rules` decide what a lap or finish earns; `RaceSession` reports it for player one only.
- A separate `achievements.json` holds unlocked ids and Quick Race wins, so time-trial record files never change in other modes.
- Unlocks go straight to EOS through `IPlatformServices`, not through the racing API. Everything unlocked is sent again at each platform sign-in.
- A shortcut counts when the kart passes, in order, the part of the branch whose road does not overlap the main road.

## Consequences

- The game decides, so a modified game can unlock anything.
- Progress earned without Epic is sent to whoever next signs in on that machine.
- Quick Race wins count from this version on; older races were not recorded.
- Nothing in the game lists achievements; Epic's overlay and store pages do.
