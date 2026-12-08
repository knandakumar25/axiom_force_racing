/**
 * The WebSocket endpoint for online races: connects sockets to the rooms in `raceRooms.js` using
 * the framing in `webSocketFrames.js`.
 */
import { createRaceRooms } from './raceRooms.js';
import { Opcode, encodeFrame, handshakeResponse, readFrame } from './webSocketFrames.js';

/**
 * Attach the race relay to an HTTP server. Upgrade requests for any other path are dropped.
 * @param {import('node:http').Server} server
 * @param {{path?: string}} [options]
 * @returns {{rooms: Map<string, object>}} the live rooms, for tests
 */
export function attachRaceRelay(server, { path = '/ws/race' } = {}) {
  const relay = createRaceRooms();
  let nextPeerId = 1;

  server.on('upgrade', (req, socket) => {
    const key = req.headers['sec-websocket-key'];
    if ((req.url || '').split('?')[0] !== path || !key) {
      socket.destroy();
      return;
    }
    socket.write(handshakeResponse(key));

    const peer = {
      id: nextPeerId++,
      roomCode: null,
      name: '',
      driverId: 'cyber-shogun',
      send(message) {
        if (socket.destroyed || !socket.writable) return;
        socket.write(encodeFrame(Opcode.TEXT, Buffer.from(JSON.stringify(message), 'utf8')));
      },
    };
    let buffer = Buffer.alloc(0);
    let closing = false;

    socket.on('data', (chunk) => {
      if (closing) return;
      buffer = Buffer.concat([buffer, chunk]);
      for (let frame = readFrame(buffer); frame; frame = readFrame(buffer)) {
        if (frame.error) {
          closing = true;
          buffer = Buffer.alloc(0);
          relay.leave(peer);
          const status = Buffer.alloc(2);
          status.writeUInt16BE(frame.error);
          socket.end(encodeFrame(Opcode.CLOSE, status), () => socket.destroy());
          return;
        }
        buffer = frame.rest;
        if (frame.opcode === Opcode.CLOSE) {
          // Nothing after a close counts, even if the client keeps its side of the connection open.
          closing = true;
          buffer = Buffer.alloc(0);
          relay.leave(peer);
          socket.end(encodeFrame(Opcode.CLOSE, Buffer.alloc(0)), () => socket.destroy());
          return;
        }
        if (frame.opcode === Opcode.PING) socket.write(encodeFrame(Opcode.PONG, frame.payload));
        else if (frame.opcode === Opcode.TEXT) relay.handle(peer, frame.payload.toString('utf8'));
      }
    });

    socket.on('close', () => relay.leave(peer));
    socket.on('error', () => relay.leave(peer));
  });

  return { rooms: relay.rooms };
}
