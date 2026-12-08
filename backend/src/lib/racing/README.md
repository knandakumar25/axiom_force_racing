# Drift Circuit server code

Everything specific to the racing game. The rest of `lib/` matches the main game's accounts API.

| File | Contents |
|---|---|
| [trialRecords.js](./trialRecords.js) | The `drift_circuit` save slot: record keys, validation, best-time merge and slot rules. |
| [trialFloors.js](./trialFloors.js) | The quickest possible three-lap total per circuit layout; quicker records are refused and not ranked. |
| [raceRelay.js](./raceRelay.js) | `attachRaceRelay(server)`: the `/ws/race` WebSocket endpoint. |
| [raceRooms.js](./raceRooms.js) | Room create, join, start, state relay and leave. |
| [webSocketFrames.js](./webSocketFrames.js) | WebSocket handshake and frame encoding and reading. |

Client messages must be masked and at most 4 KiB; the relay closes the connection otherwise.

Known limits: players are not authenticated and the server does not check movement.
