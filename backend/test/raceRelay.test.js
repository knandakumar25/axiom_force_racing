import test from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import net from 'node:net';
import { attachRaceRelay } from '../src/lib/racing/raceRelay.js';

function nextMessage(ws) {
  return new Promise((resolve, reject) => {
    const onMessage = (ev) => {
      cleanup();
      resolve(JSON.parse(ev.data));
    };
    const onError = (err) => {
      cleanup();
      reject(err);
    };
    const cleanup = () => {
      ws.removeEventListener('message', onMessage);
      ws.removeEventListener('error', onError);
    };
    ws.addEventListener('message', onMessage);
    ws.addEventListener('error', onError);
  });
}

function openSocket(url) {
  return new Promise((resolve, reject) => {
    const ws = new WebSocket(url);
    ws.addEventListener('open', () => resolve(ws), { once: true });
    ws.addEventListener('error', reject, { once: true });
  });
}

test('raceRelay creates rooms, joins peers, starts race, and relays kart state', async () => {
  const server = http.createServer();
  attachRaceRelay(server);
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address();
  const url = `ws://127.0.0.1:${port}/ws/race`;

  const host = await openSocket(url);
  const guest = await openSocket(url);
  try {
    const hostMsgPromise = nextMessage(host);
    host.send(JSON.stringify({ type: 'create', circuit: 'tokyo', driverId: 'cyber-shogun', name: 'Kaito' }));
    const created = await hostMsgPromise;
    assert.equal(created.type, 'created');
    assert.equal(created.code.length, 4);

    const hostPeerJoinedPromise = nextMessage(host);
    const guestJoinedPromise = nextMessage(guest);
    guest.send(JSON.stringify({ type: 'join', code: created.code, driverId: 'surya-prime', name: 'Arjun' }));
    const [peerJoined, joined] = await Promise.all([hostPeerJoinedPromise, guestJoinedPromise]);
    assert.equal(peerJoined.type, 'peer_joined');
    assert.equal(joined.type, 'joined');
    assert.equal(joined.peers.length, 2);

    const hostStarted = nextMessage(host);
    const guestStarted = nextMessage(guest);
    host.send(JSON.stringify({ type: 'start' }));
    const [s1, s2] = await Promise.all([hostStarted, guestStarted]);
    assert.equal(s1.type, 'started');
    assert.equal(s2.type, 'started');

    const guestStatePromise = nextMessage(guest);
    host.send(JSON.stringify({ type: 'state', x: 12.5, y: 1.0, z: -4.2, ry: 90, speed: 24.5, lap: 1, gate: 3 }));
    const relayed = await guestStatePromise;
    assert.equal(relayed.type, 'state');
    assert.equal(relayed.x, 12.5);
    assert.equal(relayed.speed, 24.5);
  } finally {
    host.close();
    guest.close();
    await new Promise((resolve) => server.close(resolve));
  }
});

/** Verifies compatibility is checked before the joining peer leaves its current room. */
test('raceRelay admits matching layouts and keeps mismatched guests in their current room', { timeout: 5000 }, async () => {
  const server = http.createServer();
  attachRaceRelay(server);
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const url = `ws://127.0.0.1:${server.address().port}/ws/race`;
  const host = await openSocket(url);
  const guest = await openSocket(url);
  try {
    // Install the response listener before sending so even a local relay cannot race it.
    function request(socket, message) {
      const response = nextMessage(socket);
      socket.send(JSON.stringify(message));
      return response;
    }
    const harbor = await request(host, { type: 'create', circuit: 'stratos-docks', revision: 2 });
    const previous = await request(guest, { type: 'create', circuit: 'little-tokyo-skyport' });
    assert.equal(harbor.revision, 2);
    assert.equal(previous.revision, 1);
    for (const layouts of [undefined, { 'stratos-docks': 1 }, { 'little-tokyo-skyport': 1 }]) {
      const rejected = await request(guest, { type: 'join', code: harbor.code, layouts });
      assert.equal(rejected.type, 'error');
      assert.match(rejected.error, /layout mismatch/i);
    }
    const stillHost = await request(guest, { type: 'start' });
    assert.equal(stillHost.type, 'started');
    assert.equal(stillHost.code, previous.code);

    const broadcast = nextMessage(host);
    const valid = await request(guest, {
      type: 'join', code: harbor.code, layouts: { 'little-tokyo-skyport': 1, 'stratos-docks': 2 }
    });
    assert.equal(valid.type, 'joined');
    assert.equal(valid.circuit, 'stratos-docks');
    assert.equal(valid.revision, 2);
    assert.equal(valid.peers.length, 2);
    assert.equal((await broadcast).type, 'peer_joined');
  } finally {
    host.close();
    guest.close();
    await new Promise((resolve) => server.close(resolve));
  }
});

/** The HTTP request that turns a bare TCP connection into a relay WebSocket. */
const UPGRADE_REQUEST = 'GET /ws/race HTTP/1.1\r\nHost: test\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n'
  + 'Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n';

/** Starts a relay on a free port and returns the server, its rooms and the port. */
async function listen() {
  const server = http.createServer();
  const { rooms } = attachRaceRelay(server);
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  return { server, rooms, port: server.address().port };
}

/**
 * Opens a bare TCP connection, upgrades it, sends one hand-built frame and returns the first frame
 * the relay answers with. The built-in WebSocket client always masks, so it cannot do this.
 */
function sendRawFrame(port, frame) {
  return new Promise((resolve, reject) => {
    const socket = net.connect(port, '127.0.0.1');
    let received = Buffer.alloc(0);
    let upgraded = false;
    socket.on('error', reject);
    // An open socket would keep server.close waiting, so give up on a silent relay.
    socket.setTimeout(2000, () => {
      socket.destroy();
      reject(new Error('the relay did not answer'));
    });
    socket.on('data', (chunk) => {
      received = Buffer.concat([received, chunk]);
      if (!upgraded) {
        const end = received.indexOf('\r\n\r\n');
        if (end < 0) return;
        upgraded = true;
        received = received.subarray(end + 4);
        socket.write(frame);
      }
      if (received.length >= 2) {
        resolve(Buffer.from(received));
        socket.destroy();
      }
    });
    socket.write(UPGRADE_REQUEST);
  });
}

/** A close frame (opcode 8) carrying the given status code. */
function assertClosedWith(answer, code) {
  assert.equal(answer[0] & 0x0f, 0x8);
  assert.equal(answer.readUInt16BE(2), code);
}

test('raceRelay closes a client that sends an unmasked frame', { timeout: 5000 }, async () => {
  const { server, port } = await listen();
  try {
    const text = Buffer.from('{"type":"create"}');
    const answer = await sendRawFrame(port, Buffer.concat([Buffer.from([0x81, text.length]), text]));
    assertClosedWith(answer, 1002);
  } finally {
    await new Promise((resolve) => server.close(resolve));
  }
});

test('raceRelay closes a client that announces an oversized message, before it arrives', { timeout: 5000 }, async () => {
  const { server, port } = await listen();
  try {
    // Header only: a masked text frame claiming one gigabyte.
    const header = Buffer.alloc(14);
    header[0] = 0x81;
    header[1] = 0x80 | 127;
    header.writeBigUInt64BE(1n << 30n, 2);
    assertClosedWith(await sendRawFrame(port, header), 1009);
  } finally {
    await new Promise((resolve) => server.close(resolve));
  }
});

test('raceRelay tells the room when a peer leaves and keeps its connection open', { timeout: 5000 }, async () => {
  const { server, port } = await listen();
  const url = `ws://127.0.0.1:${port}/ws/race`;
  const host = await openSocket(url);
  const guest = await openSocket(url);
  try {
    const created = nextMessage(host);
    host.send(JSON.stringify({ type: 'create', circuit: 'little-tokyo-skyport' }));
    const { code } = await created;
    const peerJoined = nextMessage(host);
    guest.send(JSON.stringify({ type: 'join', code }));
    const { peer } = await peerJoined;

    const left = nextMessage(host);
    guest.send(JSON.stringify({ type: 'leave' }));
    assert.deepEqual(await left, { type: 'peer_left', peerId: peer.id });
    assert.equal(guest.readyState, WebSocket.OPEN);
  } finally {
    host.close();
    guest.close();
    await new Promise((resolve) => server.close(resolve));
  }
});

/** A client frame masked with zeros, so the payload reads as written. Payload under 126 bytes. */
function maskedFrame(opcode, text) {
  const payload = Buffer.from(text);
  return Buffer.concat([Buffer.from([0x80 | opcode, 0x80 | payload.length, 0, 0, 0, 0]), payload]);
}

test('raceRelay ignores messages sent after a close frame', { timeout: 5000 }, async () => {
  const { server, rooms, port } = await listen();
  // allowHalfOpen keeps this side open after the relay ends its own, as a hostile client would.
  const socket = net.connect({ port, host: '127.0.0.1', allowHalfOpen: true });
  try {
    socket.on('error', () => {});
    await new Promise((resolve) => {
      socket.once('data', resolve);
      socket.write(UPGRADE_REQUEST);
    });
    socket.write(maskedFrame(0x8, ''));
    await new Promise((resolve) => setTimeout(resolve, 100));
    socket.write(maskedFrame(0x1, '{"type":"create","circuit":"little-tokyo-skyport"}'));
    await new Promise((resolve) => setTimeout(resolve, 100));
    assert.equal(rooms.size, 0);
  } finally {
    socket.destroy();
    await new Promise((resolve) => server.close(resolve));
  }
});
