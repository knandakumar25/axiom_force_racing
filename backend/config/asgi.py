"""ASGI entry point: `application` is what uvicorn serves. WebSocket connections go to the race
relay (`/ws/race`); HTTP goes to Django."""
import os

from django.core.asgi import get_asgi_application

os.environ.setdefault('DJANGO_SETTINGS_MODULE', 'config.settings')
django_app = get_asgi_application()

from game.racing.relay import race_relay  # noqa: E402 (needs Django settings configured first)


async def application(scope, receive, send):
    """Route by connection type; `lifespan` events are left to the server."""
    if scope['type'] == 'websocket':
        await race_relay(scope, receive, send)
    elif scope['type'] == 'http':
        await django_app(scope, receive, send)
