"""Online race rooms: create, join by 4-character code, start, relay kart state and leave.

Rooms live in memory. The server does not authenticate players or check their movement; message
field names are a contract with the game's `NetRaceClient`.

A "peer" is a `Peer`: an id, its room code, name, driver and a `send(message)` callable. Moving
bytes is the caller's job (`relay.py`). Everything here is synchronous and runs on one event loop,
so no locking is needed.
"""
import json
import secrets

ROOM_CHARS = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789'
MAX_PEERS = 10


def legacy_revision(circuit):
    """Revision that builds predating layout negotiation shipped for `circuit`."""
    return 2 if circuit in ('cyber-grave-circuit', 'apex-bastion-descent') else 1


class Peer:
    """One connected racer. `send` is a callable taking a JSON-ready dict."""

    def __init__(self, peer_id, send):
        self.id = peer_id
        self.room_code = None
        self.name = ''
        self.driver_id = 'cyber-shogun'
        self.send = send

    def describe(self):
        """The public description of this racer."""
        return {'id': self.id, 'name': self.name, 'driverId': self.driver_id}


def _is_int(value):
    """True for a whole number that is not a bool."""
    return isinstance(value, int) and not isinstance(value, bool)


def _num(value):
    """Coerce a client number like the JavaScript `Number(x) || 0`: junk and NaN become 0."""
    if isinstance(value, bool):
        return 1 if value else 0
    if isinstance(value, (int, float)) and value == value and abs(value) != float('inf'):
        return value
    return 0


def _text(value, fallback):
    """`String(value || fallback)`: falsy values use the fallback."""
    return str(value) if value else fallback


class RaceRooms:
    """The set of live rooms and the handlers for each message type."""

    def __init__(self):
        self.rooms = {}
        self._handlers = {'create': self._create, 'join': self._join, 'start': self._start,
                          'state': self._state, 'leave': lambda peer, msg: self.leave(peer)}

    def _make_code(self):
        """A 4-character code no current room uses."""
        for _ in range(32):
            code = ''.join(ROOM_CHARS[b % len(ROOM_CHARS)] for b in secrets.token_bytes(4))
            if code not in self.rooms:
                return code
        return secrets.token_hex(2).upper()

    def _room_of(self, peer):
        """The room a peer is in, or None."""
        return self.rooms.get(peer.room_code) if peer.room_code else None

    @staticmethod
    def _broadcast(room, message, sender=None):
        """Send a message to everyone in a room except `sender`."""
        for member in list(room['peers'].values()):
            if member is not sender:
                member.send(message)

    def leave(self, peer):
        """Remove a peer from its room, closing an empty room and passing on the host role."""
        if not peer.room_code:
            return
        room = self.rooms.get(peer.room_code)
        peer.room_code = None
        if room is None:
            return
        room['peers'].pop(peer.id, None)
        self._broadcast(room, {'type': 'peer_left', 'peerId': peer.id})
        if not room['peers']:
            del self.rooms[room['code']]
        elif room['hostId'] == peer.id:
            room['hostId'] = next(iter(room['peers']))

    def _create(self, peer, msg):
        """Open a room for the sender, who becomes its host."""
        circuit = _text(msg.get('circuit'), 'tokyo')
        revision = msg['revision'] if 'revision' in msg and msg['revision'] is not None else legacy_revision(circuit)
        if not _is_int(revision) or revision < 1:
            peer.send({'type': 'error', 'error': 'Invalid circuit layout revision'})
            return
        self.leave(peer)
        code = self._make_code()
        peer.name = _text(msg.get('name'), f'Racer {peer.id}')[:24]
        peer.driver_id = _text(msg.get('driverId'), 'cyber-shogun')
        peer.room_code = code
        self.rooms[code] = {'code': code, 'circuit': circuit, 'revision': revision, 'hostId': peer.id,
                            'started': False, 'peers': {peer.id: peer}}
        peer.send({'type': 'created', 'code': code, 'peerId': peer.id, 'circuit': circuit,
                   'revision': revision, 'peers': [peer.describe()]})

    def _join(self, peer, msg):
        """Add the sender to an existing room whose track layout their build supports."""
        code = str(msg.get('code') or '').strip().upper()
        room = self.rooms.get(code)
        if room is None:
            peer.send({'type': 'error', 'error': 'Room not found'})
            return
        # A code can target a different circuit from the guest's Race Setup selection.
        if 'layouts' not in msg:
            supported = legacy_revision(room['circuit'])
        else:
            layouts = msg['layouts']
            supported = layouts.get(room['circuit']) if isinstance(layouts, dict) else None
        if supported != room['revision'] or isinstance(supported, bool):
            peer.send({'type': 'error', 'error':
                       'Circuit layout mismatch. Update both games to the same layout before joining.'})
            return
        if len(room['peers']) >= MAX_PEERS:
            peer.send({'type': 'error', 'error': 'Room is full'})
            return
        self.leave(peer)
        peer.name = _text(msg.get('name'), f'Racer {peer.id}')[:24]
        peer.driver_id = _text(msg.get('driverId'), 'surya-prime')
        peer.room_code = code
        room['peers'][peer.id] = peer
        peer.send({'type': 'joined', 'code': code, 'peerId': peer.id, 'circuit': room['circuit'],
                   'revision': room['revision'], 'peers': [p.describe() for p in room['peers'].values()]})
        self._broadcast(room, {'type': 'peer_joined', 'peer': peer.describe()}, peer)

    def _start(self, peer, msg):
        """Let the host start the race for everyone in the room."""
        room = self._room_of(peer)
        if room is None or room['hostId'] != peer.id:
            return
        room['started'] = True
        self._broadcast(room, {'type': 'started', 'code': room['code'], 'circuit': room['circuit'],
                               'revision': room['revision'],
                               'peers': [p.describe() for p in room['peers'].values()]})

    def _state(self, peer, msg):
        """Forward the sender's kart pose and progress to the others, keeping only known fields."""
        room = self._room_of(peer)
        if room is None:
            return
        driver = msg.get('driverId')
        self._broadcast(room, {
            'type': 'state', 'peerId': peer.id,
            'driverId': driver if isinstance(driver, str) else peer.driver_id,
            'x': _num(msg.get('x')), 'y': _num(msg.get('y')), 'z': _num(msg.get('z')),
            'ry': _num(msg.get('ry')), 'speed': _num(msg.get('speed')),
            'lap': _num(msg.get('lap')), 'gate': _num(msg.get('gate')),
        }, peer)

    def handle(self, peer, raw):
        """Parse one text message and run its handler; unknown types are ignored."""
        try:
            msg = json.loads(raw)
        except ValueError:
            peer.send({'type': 'error', 'error': 'Invalid JSON'})
            return
        if not isinstance(msg, dict) or not isinstance(msg.get('type'), str) or msg['type'] not in self._handlers:
            return
        self._handlers[msg['type']](peer, msg)
