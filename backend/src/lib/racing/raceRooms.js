/**
 * Online race rooms: create, join by 4-character code, start, relay kart state and leave.
 * Rooms live in memory. The server does not authenticate players or check their movement; message
 * field names are a contract with the game's `NetRaceClient`.
 *
 * A "peer" is `{id, roomCode, name, driverId, send(message)}`; transport is the caller's job.
 */
import { randomBytes } from 'node:crypto';

const ROOM_CHARS = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
const MAX_PEERS = 10;

/**
 * Builds predating layout negotiation support the revisions that shipped before it.
 * @param {string} circuit circuit id
 */
function legacyRevision(circuit) {
  return circuit === 'cyber-grave-circuit' || circuit === 'apex-bastion-descent' ? 2 : 1;
}

/**
 * A code no current room uses.
 * @param {Map<string, object>} rooms
 */
function makeRoomCode(rooms) {
  for (let i = 0; i < 32; i++) {
    let code = '';
    const bytes = randomBytes(4);
    for (let j = 0; j < 4; j++) code += ROOM_CHARS[bytes[j] % ROOM_CHARS.length];
    if (!rooms.has(code)) return code;
  }
  return randomBytes(2).toString('hex').toUpperCase();
}

/** The public description of one racer. */
const describe = (peer) => ({ id: peer.id, name: peer.name, driverId: peer.driverId });

/** Everyone in a room, in the order they joined. */
const roster = (room) => [...room.peers.values()].map(describe);

/**
 * Create an empty set of rooms with its message handlers.
 * @returns {{rooms: Map<string, object>, handle: (peer: object, raw: string) => void, leave: (peer: object) => void}}
 */
export function createRaceRooms() {
  const rooms = new Map();

  /** The room a peer is in, or null. */
  const roomOf = (peer) => (peer.roomCode ? rooms.get(peer.roomCode) : null);

  /** Send a message to everyone in a room except `from`. */
  function broadcast(room, message, from) {
    for (const member of room.peers.values()) {
      if (member !== from) member.send(message);
    }
  }

  /** Remove a peer from its room, closing an empty room and passing on the host role. */
  function leave(peer) {
    if (!peer.roomCode) return;
    const room = rooms.get(peer.roomCode);
    peer.roomCode = null;
    if (!room) return;
    room.peers.delete(peer.id);
    broadcast(room, { type: 'peer_left', peerId: peer.id });
    if (room.peers.size === 0) {
      rooms.delete(room.code);
    } else if (room.hostId === peer.id) {
      room.hostId = room.peers.values().next().value.id;
    }
  }

  /** Open a room for the sender, who becomes its host. */
  function create(peer, msg) {
    const circuit = String(msg.circuit || 'tokyo');
    const revision = msg.revision ?? legacyRevision(circuit);
    if (!Number.isSafeInteger(revision) || revision < 1) {
      peer.send({ type: 'error', error: 'Invalid circuit layout revision' });
      return;
    }
    leave(peer);
    const code = makeRoomCode(rooms);
    peer.name = String(msg.name || `Racer ${peer.id}`).slice(0, 24);
    peer.driverId = String(msg.driverId || 'cyber-shogun');
    peer.roomCode = code;
    const room = { code, circuit, revision, hostId: peer.id, started: false, peers: new Map([[peer.id, peer]]) };
    rooms.set(code, room);
    peer.send({ type: 'created', code, peerId: peer.id, circuit, revision, peers: [describe(peer)] });
  }

  /** Add the sender to an existing room whose track layout their build supports. */
  function join(peer, msg) {
    const code = String(msg.code || '').trim().toUpperCase();
    const room = rooms.get(code);
    if (!room) {
      peer.send({ type: 'error', error: 'Room not found' });
      return;
    }
    // A code can target a different circuit from the guest's Race Setup selection.
    const supported = msg.layouts === undefined ? legacyRevision(room.circuit)
      : (msg.layouts && Object.hasOwn(msg.layouts, room.circuit) ? msg.layouts[room.circuit] : null);
    if (supported !== room.revision) {
      peer.send({ type: 'error', error: 'Circuit layout mismatch. Update both games to the same layout before joining.' });
      return;
    }
    if (room.peers.size >= MAX_PEERS) {
      peer.send({ type: 'error', error: 'Room is full' });
      return;
    }
    leave(peer);
    peer.name = String(msg.name || `Racer ${peer.id}`).slice(0, 24);
    peer.driverId = String(msg.driverId || 'surya-prime');
    peer.roomCode = code;
    room.peers.set(peer.id, peer);
    peer.send({ type: 'joined', code, peerId: peer.id, circuit: room.circuit, revision: room.revision, peers: roster(room) });
    broadcast(room, { type: 'peer_joined', peer: describe(peer) }, peer);
  }

  /** Let the host start the race for everyone in the room. */
  function start(peer) {
    const room = roomOf(peer);
    if (!room || room.hostId !== peer.id) return;
    room.started = true;
    broadcast(room, { type: 'started', code: room.code, circuit: room.circuit, revision: room.revision, peers: roster(room) });
  }

  /** Forward the sender's kart pose and progress to the others, keeping only known fields. */
  function state(peer, msg) {
    const room = roomOf(peer);
    if (!room) return;
    broadcast(room, {
      type: 'state',
      peerId: peer.id,
      driverId: typeof msg.driverId === 'string' ? msg.driverId : peer.driverId,
      x: Number(msg.x) || 0,
      y: Number(msg.y) || 0,
      z: Number(msg.z) || 0,
      ry: Number(msg.ry) || 0,
      speed: Number(msg.speed) || 0,
      lap: Number(msg.lap) || 0,
      gate: Number(msg.gate) || 0,
    }, peer);
  }

  const handlers = { create, join, start, state, leave };

  /** Parse one text message and run its handler; unknown types are ignored. */
  function handle(peer, raw) {
    let msg;
    try {
      msg = JSON.parse(raw);
    } catch {
      peer.send({ type: 'error', error: 'Invalid JSON' });
      return;
    }
    if (!msg || typeof msg.type !== 'string' || !Object.hasOwn(handlers, msg.type)) return;
    handlers[msg.type](peer, msg);
  }

  return { rooms, handle, leave };
}
