"""The race relay: room rules (`RaceRooms`) and the ASGI websocket handler (`race_relay`)."""
import asyncio
import json

from django.test import SimpleTestCase

from game.racing import relay
from game.racing.rooms import Peer, RaceRooms


class FakePeer(Peer):
    """A peer that records what it is sent."""

    def __init__(self, peer_id):
        self.inbox = []
        super().__init__(peer_id, self.inbox.append)


def say(rooms, peer, **message):
    """Send one message as `peer` and return the newest reply it received."""
    rooms.handle(peer, json.dumps(message))
    return peer.inbox[-1] if peer.inbox else None


class RoomTests(SimpleTestCase):
    def setUp(self):
        self.rooms = RaceRooms()
        self.host, self.guest = FakePeer(1), FakePeer(2)

    def test_create_join_start_and_relay_state(self):
        created = say(self.rooms, self.host, type='create', circuit='tokyo', driverId='cyber-shogun', name='Kaito')
        self.assertEqual((created['type'], len(created['code'])), ('created', 4))
        joined = say(self.rooms, self.guest, type='join', code=created['code'], driverId='surya-prime', name='Arjun')
        self.assertEqual((joined['type'], len(joined['peers'])), ('joined', 2))
        self.assertEqual(self.host.inbox[-1]['type'], 'peer_joined')
        say(self.rooms, self.host, type='start')
        self.assertEqual((self.host.inbox[-1]['type'], self.guest.inbox[-1]['type']), ('started', 'started'))
        say(self.rooms, self.host, type='state', x=12.5, y=1.0, z=-4.2, ry=90, speed=24.5, lap=1, gate=3, junk='x')
        relayed = self.guest.inbox[-1]
        self.assertEqual((relayed['type'], relayed['x'], relayed['speed']), ('state', 12.5, 24.5))
        self.assertNotIn('junk', relayed)

    def test_layout_check_happens_before_leaving_current_room(self):
        harbor = say(self.rooms, self.host, type='create', circuit='stratos-docks', revision=2)
        previous = say(self.rooms, self.guest, type='create', circuit='little-tokyo-skyport')
        self.assertEqual((harbor['revision'], previous['revision']), (2, 1))
        for layouts in (None, {'stratos-docks': 1}, {'little-tokyo-skyport': 1}):
            message = {'type': 'join', 'code': harbor['code']}
            if layouts is not None:
                message['layouts'] = layouts
            self.rooms.handle(self.guest, json.dumps(message))
            self.assertIn('layout mismatch', self.guest.inbox[-1]['error'].lower())
        still_host = say(self.rooms, self.guest, type='start')
        self.assertEqual((still_host['type'], still_host['code']), ('started', previous['code']))
        valid = say(self.rooms, self.guest, type='join', code=harbor['code'],
                    layouts={'little-tokyo-skyport': 1, 'stratos-docks': 2})
        self.assertEqual((valid['type'], valid['circuit'], valid['revision'], len(valid['peers'])),
                         ('joined', 'stratos-docks', 2, 2))
        self.assertEqual(self.host.inbox[-1]['type'], 'peer_joined')

    def test_leaving_tells_the_room_and_hands_over_host(self):
        code = say(self.rooms, self.host, type='create', circuit='little-tokyo-skyport')['code']
        say(self.rooms, self.guest, type='join', code=code)
        peer_id = self.host.inbox[-1]['peer']['id']
        say(self.rooms, self.guest, type='leave')
        self.assertEqual(self.host.inbox[-1], {'type': 'peer_left', 'peerId': peer_id})
        say(self.rooms, self.host, type='leave')
        self.assertEqual(self.rooms.rooms, {})

    def test_bad_input_is_handled(self):
        self.rooms.handle(self.host, 'not json')
        self.assertEqual(self.host.inbox[-1], {'type': 'error', 'error': 'Invalid JSON'})
        self.assertEqual(say(self.rooms, self.host, type='create', revision=0)['error'], 'Invalid circuit layout revision')
        self.assertEqual(say(self.rooms, self.host, type='join', code='ZZZZ')['error'], 'Room not found')
        before = len(self.host.inbox)
        self.rooms.handle(self.host, '{"type":"nope"}')
        self.rooms.handle(self.host, '[]')
        self.assertEqual(len(self.host.inbox), before)

    def test_room_full(self):
        code = say(self.rooms, self.host, type='create', circuit='little-tokyo-skyport')['code']
        for i in range(2, 11):
            say(self.rooms, FakePeer(i), type='join', code=code)
        self.assertEqual(say(self.rooms, FakePeer(11), type='join', code=code)['error'], 'Room is full')


class Socket:
    """A scripted ASGI websocket connection."""

    def __init__(self, path='/ws/race'):
        self.scope = {'type': 'websocket', 'path': path}
        self.incoming = asyncio.Queue()
        self.sent = asyncio.Queue()
        self.incoming.put_nowait({'type': 'websocket.connect'})

    async def receive(self):
        return await self.incoming.get()

    async def send(self, event):
        await self.sent.put(event)

    def say(self, text):
        self.incoming.put_nowait({'type': 'websocket.receive', 'text': text})

    async def next_json(self):
        event = await asyncio.wait_for(self.sent.get(), 2)
        return json.loads(event['text'])


class RelayTests(SimpleTestCase):
    def setUp(self):
        relay.rooms.rooms.clear()

    def run_relay(self, socket):
        return asyncio.ensure_future(relay.race_relay(socket.scope, socket.receive, socket.send))

    def test_two_sockets_race(self):
        async def scenario():
            host, guest = Socket(), Socket()
            tasks = [self.run_relay(host), self.run_relay(guest)]
            self.assertEqual((await host.sent.get())['type'], 'websocket.accept')
            await guest.sent.get()
            host.say(json.dumps({'type': 'create', 'circuit': 'tokyo', 'name': 'Kaito'}))
            created = await host.next_json()
            self.assertEqual(created['type'], 'created')
            guest.say(json.dumps({'type': 'join', 'code': created['code']}))
            self.assertEqual((await guest.next_json())['type'], 'joined')
            self.assertEqual((await host.next_json())['type'], 'peer_joined')
            host.say(json.dumps({'type': 'state', 'x': 3, 'speed': 9}))
            self.assertEqual((await guest.next_json())['x'], 3)
            guest.incoming.put_nowait({'type': 'websocket.disconnect'})
            self.assertEqual((await host.next_json())['type'], 'peer_left')
            host.incoming.put_nowait({'type': 'websocket.disconnect'})
            await asyncio.gather(*tasks)
            self.assertEqual(relay.rooms.rooms, {})
        asyncio.run(scenario())

    def test_other_paths_are_refused(self):
        async def scenario():
            socket = Socket('/ws/other')
            await self.run_relay(socket)
            self.assertEqual((await socket.sent.get())['type'], 'websocket.close')
        asyncio.run(scenario())

    def test_oversized_message_closes_with_1009_and_nothing_is_created(self):
        async def scenario():
            socket = Socket()
            task = self.run_relay(socket)
            await socket.sent.get()
            socket.say('{"type":"create","name":"' + 'x' * 5000 + '"}')
            event = await asyncio.wait_for(socket.sent.get(), 2)
            self.assertEqual((event['type'], event['code']), ('websocket.close', 1009))
            await task
            self.assertEqual(relay.rooms.rooms, {})
        asyncio.run(scenario())
