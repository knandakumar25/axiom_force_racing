"""The WebSocket endpoint for online races (`/ws/race`): connects ASGI websocket connections to the
rooms in `rooms.py`. No Django Channels is needed; `config/asgi.py` routes websocket scopes here
and everything else to Django.

The ASGI server (uvicorn) does the RFC 6455 framing, so masking, ping/pong and close handshakes
are its job. This module only enforces the relay's own limits.
"""
import asyncio
import itertools
import json

from .rooms import Peer, RaceRooms

#: The largest message a client may send. The game's biggest, a join listing every circuit layout,
#: is under 1 KiB.
MAX_PAYLOAD = 4096

#: Close code from RFC 6455 section 7.4.1 for a message that is too big.
CLOSE_TOO_BIG = 1009

#: The one shared set of rooms for this process.
rooms = RaceRooms()
_peer_ids = itertools.count(1)


async def race_relay(scope, receive, send, path='/ws/race'):
    """ASGI websocket application. Connections to any path other than `path` are refused (403)."""
    message = await receive()  # the connect event
    if message['type'] != 'websocket.connect':
        return
    if scope.get('path') != path:
        await send({'type': 'websocket.close', 'code': 1008})
        return
    await send({'type': 'websocket.accept'})

    async def deliver(payload):
        """Peer.send: serialise a message and write it to this socket, ignoring a dead socket."""
        try:
            await send({'type': 'websocket.send', 'text': json.dumps(payload, separators=(',', ':'))})
        except Exception:  # the socket closed between a broadcast and this write
            pass

    # `Peer.send` is synchronous (rooms are plain code), so hand each write to the event loop in order.
    queue = asyncio.Queue()
    peer = Peer(next(_peer_ids), queue.put_nowait)

    async def writer():
        while True:
            payload = await queue.get()
            if payload is None:
                return
            await deliver(payload)

    writer_task = asyncio.ensure_future(writer())
    try:
        while True:
            event = await receive()
            if event['type'] == 'websocket.disconnect':
                break
            text = event.get('text')
            if text is None and event.get('bytes') is not None:
                text = event['bytes'].decode('utf-8', 'replace')
            if text is None:
                continue
            if len(text.encode('utf-8')) > MAX_PAYLOAD:
                await send({'type': 'websocket.close', 'code': CLOSE_TOO_BIG})
                break
            rooms.handle(peer, text)
    finally:
        rooms.leave(peer)
        queue.put_nowait(None)
        await writer_task
