"""Request limits and the client address they are keyed on.

- `client_ip` trusts `X-Forwarded-For` only when the request comes from the reverse proxy
  (`TRUSTED_PROXY_HOST`, looked up by name, or an address in `TRUSTED_PROXY_ADDRESSES`); anyone
  else is keyed on the socket address whatever header they send.
- The throttle classes are sliding-window limiters keyed on the client IP (IPv6 grouped by /64,
  the block one client usually holds), a username, or a user id. Stale keys are swept and the map
  is capped, so rotating keys cannot grow memory without bound.

Counts live in this process's memory (as Django's default cache did); a restart clears them.
Throttle classes raise `ApiError(429)` themselves so the body and `Retry-After` header are exact.
"""
import ipaddress
import math
import socket
import threading
import time
from collections import OrderedDict

from django.conf import settings
from rest_framework.throttling import BaseThrottle

from .errors import ApiError

MAX_KEYS = 50_000
_REGISTRY = []


class SlidingWindow:
    """Hit counter per key over a sliding window, with least-recently-used eviction."""

    def __init__(self, window_seconds):
        self.window = window_seconds
        self.hits = OrderedDict()
        self.lock = threading.Lock()
        _REGISTRY.append(self)

    def hit(self, key, limit):
        """Count one request for `key`. Returns None when allowed, else the seconds to wait."""
        now = time.monotonic()
        with self.lock:
            recent = [t for t in self.hits.pop(key, []) if now - t < self.window]
            if len(recent) >= limit:
                self.hits[key] = recent
                return max(1, math.ceil(self.window - (now - recent[0])))
            recent.append(now)
            self.hits[key] = recent  # re-inserted last, so dict order tracks recent use
            while len(self.hits) > MAX_KEYS:
                self.hits.popitem(last=False)
            return None

    def reset(self):
        """Forget every count (tests)."""
        with self.lock:
            self.hits.clear()


def reset_throttles():
    """Reset every limiter (tests call this between cases)."""
    for window in _REGISTRY:
        window.reset()


def normalize_ip(value):
    """Reduce `::ffff:1.2.3.4` to `1.2.3.4`; None for anything that is not an IP address."""
    text = str(value or '').strip()
    try:
        ip = ipaddress.ip_address(text)
    except ValueError:
        return None
    if isinstance(ip, ipaddress.IPv6Address) and ip.ipv4_mapped:
        ip = ip.ipv4_mapped
    return str(ip)


def limit_key_for_ip(ip):
    """The /64 network of an IPv6 address, or an IPv4 address unchanged."""
    parsed = ipaddress.ip_address(ip)
    if parsed.version == 6:
        return f'{ipaddress.ip_network(f"{ip}/64", strict=False).network_address}/64'
    return ip


_resolved = {'at': 0.0, 'addresses': set()}


def _trusted_addresses():
    """Trusted proxy addresses: fixed ones plus the proxy host's current addresses (re-resolved
    every 30 seconds; a lookup failure just means no host address is trusted)."""
    fixed = {normalize_ip(a) for a in settings.TRUSTED_PROXY_ADDRESSES} - {None}
    host = settings.TRUSTED_PROXY_HOST
    if host and time.monotonic() - _resolved['at'] > 30:
        _resolved['at'] = time.monotonic()
        try:
            _resolved['addresses'] = {normalize_ip(info[4][0]) for info in socket.getaddrinfo(host, None)} - {None}
        except OSError:
            _resolved['addresses'] = set()
    return fixed | (_resolved['addresses'] if host else set())


def client_ip(request):
    """The caller's address: the last `X-Forwarded-For` entry (the one the proxy appended) when
    the socket peer is a trusted proxy, otherwise the socket address. None when unusable."""
    peer = normalize_ip(request.META.get('REMOTE_ADDR'))
    if peer and peer in _trusted_addresses():
        forwarded = [p.strip() for p in request.META.get('HTTP_X_FORWARDED_FOR', '').split(',') if p.strip()]
        last = normalize_ip(forwarded[-1]) if forwarded else None
        if last:
            return last
    return peer


def ip_key(request, scope):
    """A limiter key for the caller's address (grouped by /64 for IPv6)."""
    ip = client_ip(request)
    return f'{scope}:{limit_key_for_ip(ip) if ip else "unknown"}'


class WindowThrottle(BaseThrottle):
    """Base class: subclasses set `window` (seconds), `limit()` and `key(request)`."""

    window = 60
    store = None

    def __init_subclass__(cls, **kwargs):
        super().__init_subclass__(**kwargs)
        cls.store = SlidingWindow(cls.window)

    def limit(self):
        """The current limit, read per request so tests can change settings."""
        raise NotImplementedError

    def key(self, request):
        """The key to count against, or None to not count this request."""
        raise NotImplementedError

    def allow_request(self, request, view):
        key = self.key(request)
        if key is None:
            return True
        wait = self.store.hit(key, self.limit())
        if wait is not None:
            raise ApiError(429, {'detail': f'Request was throttled. Expected available in {wait} seconds.'},
                           {'Retry-After': str(wait)})
        return True


class AuthPerIpThrottle(WindowThrottle):
    """Login, register, 2FA login verification and token refresh: per client IP per minute."""

    def limit(self):
        return settings.AUTH_PER_IP_PER_MINUTE

    def key(self, request):
        return ip_key(request, 'auth')


class LoginPerUserThrottle(WindowThrottle):
    """Login attempts per username in 15 minutes, so spread-out guessing still stops."""

    window = 15 * 60

    def limit(self):
        return settings.LOGIN_PER_USER_PER_15_MIN

    def key(self, request):
        data = request.data
        username = data.get('username') if hasattr(data, 'get') else None
        return f'login:{username}' if isinstance(username, str) and username else None


class BrowserThrottle(WindowThrottle):
    """Browser sign-in routes: per client IP per minute (they are anonymous)."""

    def limit(self):
        return settings.BROWSER_THROTTLE_PER_MINUTE

    def key(self, request):
        return ip_key(request, 'browser')


class GameWriteThrottle(WindowThrottle):
    """Game save writes per signed-in user per minute; must run after authentication."""

    def limit(self):
        return settings.GAME_WRITES_PER_USER_PER_MINUTE

    def key(self, request):
        user = request.user
        return f'game-write:{user.pk}' if user is not None else None


class LeaderboardThrottle(WindowThrottle):
    """The public leaderboard: per client IP per minute."""

    def limit(self):
        return settings.LEADERBOARD_PER_IP_PER_MINUTE

    def key(self, request):
        return ip_key(request, 'leaderboard')
