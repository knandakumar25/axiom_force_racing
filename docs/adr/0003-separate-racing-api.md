# 0003. The racer has its own API and database

Status: accepted, 2026-12-08 (records an existing choice).

## Context

The main game already has an accounts API. The racer is a separate repository and product.

## Decision

Run a separate Express API and PostgreSQL volume (`127.0.0.1:8001` and `5433`). The account, sign-in and mail code follows the main game's design; Drift Circuit rules are kept apart in `backend/src/lib/racing/`.

## Alternatives

- One shared API: one account for both games, but a change for one game could break the other, and the data would be mixed.

## Consequences

- Players have separate accounts per game.
- Fixes to shared account code must be applied in both repositories.
- The shared website proxies to the main game's API, so fresh racing sign-in needs its own approval page (not built).
