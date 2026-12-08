# Drift Circuit server code

Everything specific to the racing game. The rest of `lib/` matches the main game's accounts API.

| File | Contents |
|---|---|
| [trialRecords.js](./trialRecords.js) | The `drift_circuit` save slot: record keys, validation, best-time merge and slot rules. |
| [raceRelay.js](./raceRelay.js) | `attachRaceRelay(server)`: the `/ws/race` WebSocket endpoint. |
| [raceRooms.js](./raceRooms.js) | Room create, join, start, state relay and leave. |
| [webSocketFrames.js](./webSocketFrames.js) | WebSocket handshake and frame encoding and reading. |

Known limits: players are not authenticated, the server does not check movement, and message size is not limited.
