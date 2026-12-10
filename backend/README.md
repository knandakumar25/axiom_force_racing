# Racing API

## System overview

Django 6 and Django REST Framework serve the Drift Circuit game's password sign-in, Clerk browser
sign-in, onboarding, profiles, emailed security codes, per-account saves and the online race
relay. It replaces the Express (Node) API and keeps its `/api/auth/` and `/api/game/` paths, JSON
shapes, `accounts_*` and `game_*` table names and `/ws/race` WebSocket. The account, sign-in and
save code is a copy of the main game's accounts API (the `accounts/backend/` folder of the separate
`axiom_force_unity` repository, the source of truth); the Drift Circuit rules live apart in `game/racing/`.

## Standalone, with one optional sibling

This repository runs on its own: create the venv, set the environment variables and run `manage.py serve`.
It needs no other repository at run time. Only `tools/sync_shared.py` reads the main game's repository,
and `WEBSITE_DIST` (default `../../axiom_force_website/dist`) is used only to serve a built website.

## Setup and commands

Run from this folder, in PowerShell. Requires Python 3.12 or newer and a local PostgreSQL.

```powershell
python -m venv .venv
.\.venv\Scripts\python -m pip install -r requirements.txt
# environment (see ..\.env.example): DB_PASSWORD, JWT_SIGNING_KEY (32+ characters), PORT=8001, ...
.\.venv\Scripts\python manage.py serve          # migrate, then serve HTTP and /ws/race on PORT
.\.venv\Scripts\python manage.py test           # needs CREATEDB; uses its own test database
.\.venv\Scripts\python manage.py cleanup        # one expired-data cleanup pass
```

The database (`DB_NAME`) must exist. `serve` applies migrations with `--fake-initial`, so a
database made by the Express version (including its `game_slot_doc_key_idx` index) is adopted in
place.

## Layout

- `config/`: settings (from environment variables), URLs, WSGI, ASGI (routes `/ws/race` to the relay) and `e2e_*` for the browser test.
- `accounts/`: identical to the main game's accounts app.
- `game/`: save slots, retry-safe commits, account documents and the leaderboard (as the main game), plus:
  - `game/racing/trials.py`: the `drift_circuit` slot, trial document keys, record validation and merging, the per-circuit board.
  - `game/racing/floors.py`: the shortest believable total for each served circuit layout.
  - `game/racing/rooms.py`: in-memory race rooms (create, join by code, start, relay state, leave).
  - `game/racing/relay.py`: the ASGI websocket endpoint (`/ws/race`) over those rooms.
- `scripts/`: the browser-test proxy ([README](./scripts/README.md)).
- `tools/sync_shared.py`: keeps the shared account code identical to the main game's (see below).

## Epic sign-in (racing only)

`epic/` is not shared with the main game; the shared `config/` files load it only because the folder exists. Set `EPIC_CLIENT_ID` (empty refuses every Epic token). All routes are POST, throttled per address, and take `id_token`, an Epic Account Services ID token.

| Route | Effect |
|---|---|
| `/api/auth/epic/` | Sign in; the first time, creates a `Driver-xxxxxxxx` account with a placeholder `@epic.invalid` address |
| `/api/auth/epic/link/` | With the existing account's Bearer token: move the Epic account to it and delete the auto-created account and its cloud saves |
| `/api/auth/epic/delete/` | With `confirmation: "DELETE"`: delete an auto-created account. A linked account is refused and is deleted from the website |

The Epic token is accepted until it expires, including for deletion. There is no unlink route. The game calls them from `Runtime/Online/RacingApiSession.cs`; run `manage.py migrate` before the first real sign-in.

## Keeping the shared code in step

The account code is copied because the repositories are separate. Fix bugs in the main game's
`accounts/backend/` first, then from this folder run `python tools/sync_shared.py --check` (lists drift, exits 1)
and `python tools/sync_shared.py` (copies the files over; pass `--source <path>` if the repositories are not
side by side). Files racing keeps its own version of are listed in the script (`serve.py`, `game/saves.py`, `game/views.py`).
Run the tests after a sync.

## Invariants

- Trial documents (`trial_<circuit>_r<revision>`) live only in the `drift_circuit` slot, must match their key, and are merged: the fastest total owns the run data, `BestLap` is the minimum of both.
- A total below the circuit's floor in `floors.py` is refused and left off the leaderboard.
- Race messages are at most 4096 bytes; a larger one closes the socket with code 1009. Rooms hold up to 10 racers and live in process memory, so a restart ends every race.
- The relay does not authenticate racers or check their movement.
- The rest of the invariants are those of the main game's accounts API.

## Side effects

- `serve` opens a uvicorn listener, applies migrations and runs an hourly cleanup thread.
- Clerk and Resend calls are outgoing HTTP. Without `RESEND_API_KEY` mail is printed to the console.

## Verification

`manage.py test` runs the account and save tests plus the racing rules and relay tests against PostgreSQL. It does not exercise real Clerk or Resend.
