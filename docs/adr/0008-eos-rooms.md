# 0008. Online rooms are Epic lobbies with peer-to-peer poses

Accepted 2026-12-10. Follows [0007](0007-eos-identity.md).

## Context

The race relay in the Django API holds rooms and forwards kart poses. The API is being retired.

## Decision

- `IRaceRoom` is what the game sees. `PlatformRaceRoom` holds the room rules over `IPlatformRooms` (EOS in the game, a stand-in in tests). `NetRaceClient`, the relay client, remains only for builds without the Epic plugin, until the API is removed.
- A room is a public lobby found by a 4-character code attribute, with up to 10 members. The lobby owner is the host.
- Poses are unreliable peer-to-peer messages, 20 a second, with relays forced so players never learn each other's IP address.
- Messages are accepted only from members of the same lobby. A pose that is oversized, damaged or not a finite number is dropped.

## Consequences

- Online play needs an Epic or guest sign-in.
- A player joining a room already racing can enter at once.
- Nothing checks that another player's movement is possible, as before.
- Forced relays add some delay compared with a direct connection.
- Joining and pose exchange have not run between two real players.
