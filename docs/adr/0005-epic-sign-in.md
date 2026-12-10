# 0005. Epic sign-in through an optional platform assembly

Superseded by [0007](0007-eos-identity.md) (2026-12-10): the game no longer signs in to the racing API with Epic.

Status: accepted, 2026-12-10.

## Context

The owner plans an Epic Games Store release. Players there are already signed in to Epic, and a second browser sign-in is a poor first launch. The game must still build and run without the Epic plugin, which is kept out of Git, and the main game's account code is shared with this API.

## Decision

- Epic signs the player in directly. The racing API verifies the Epic Auth ID token and creates a racing account on first use. The player can link an existing account, proved by the existing browser sign-in.
- `IPlatformServices` (in `Online`) is all the game knows. `DriftCircuit.Eos` implements it and registers itself; it compiles only when the plugin is installed and `EOS_DISABLE` is not set.
- Epic is contacted only when the Epic Games Launcher started the game, or in the Editor after **Drift Circuit > Epic Dev Sign-In** is ticked. Tests that replace the save store never get a real platform.
- Epic sessions are kept in memory, never written to disk, so the Epic account in use always decides who is playing.
- The backend part is a racer-only Django app (`backend/epic/`). The shared settings and URLs load it only when its folder exists.

## Alternatives

- Require linking before first use: fewer duplicate accounts, but an extra step the owner did not want.
- A column on the shared user table: simpler queries, but it would change the main game's database.

## Consequences

- A player who signs in with Epic first and links later loses the auto-created account's cloud saves; the game uploads its local records to the linked account.
- An auto-created account has no email, so it is deleted from the game with an Epic token. A linked account is deleted from the website.
- There is no unlink.
- A store release still needs a hosted HTTPS racing API; the default address is `127.0.0.1`.
