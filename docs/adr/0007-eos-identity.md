# 0007. Epic Online Services is the player's identity

Accepted 2026-12-10. Replaces [0005](0005-epic-sign-in.md).

## Context

The owner chose to move accounts, saves and multiplayer to Epic Online Services and retire the Django API. There is only test data to leave behind.

## Decision

- The signed-in player is an EOS Connect user: either from an Epic account or from a guest Device ID. A guest can link an Epic account.
- Nothing contacts Epic until the player chooses a sign-in, has chosen one before, or the Epic Games Launcher started the game. The game is fully playable signed out.
- Tests that replace the save store or record folder never get the real platform.
- The browser sign-in against the racing API remains only for builds without the Epic plugin, until the API is removed.

## Consequences

- Until records move to Epic, a signed-in player's laps are not backed up or ranked.
- "Delete My Data" removes cloud files and a guest's device sign-in. A client cannot delete achievements or stats; this needs an answer before a store release.
- Linking a guest to an Epic account that already has progress switches to that progress; the guest's is not merged.
- `backend/epic/` is now unused by the game and goes with the rest of the API.
