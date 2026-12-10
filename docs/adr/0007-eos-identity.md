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

- Records go to Player Data Storage, one file per circuit layout, merged with the cloud copy before writing; leaderboards are one MIN stat per layout in milliseconds. Records are uploaded only, never copied back. Two computers writing at the same moment can lose one write, and times can be faked; impossibly quick ones are refused and hidden.
- "Delete My Data" removes cloud files and a guest's device sign-in. A client cannot delete achievements or stats; this needs an answer before a store release.
- Linking a guest to an Epic account that already has progress switches to that progress; the guest's is not merged.
- `backend/epic/` is now unused by the game and goes with the rest of the API.
- EOS is enabled on Android and iOS at the owner's request; mobile is not yet compiled or built.
- Leaderboard names come from Epic's account lookup. Guest sign-ins have none, so they show as "Racer".
