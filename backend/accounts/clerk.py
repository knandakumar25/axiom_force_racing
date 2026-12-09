"""Clerk: verify a browser's Clerk session token and look users up in Clerk's Backend API.

Nothing here reads a secret or touches the network until a function is called.
"""
import json
import logging
import re
from urllib.parse import quote

import jwt
from django.conf import settings

from . import http
from .errors import auth_failed

logger = logging.getLogger(__name__)

# Clerk user ids look like "user_2abc...". Checked before the id goes into a URL path, so
# "user_a/../../x" cannot reshape the request, and a made-up id never reaches the network.
USER_ID_RE = re.compile(r'^user_[A-Za-z0-9]{1,60}$')


class ClerkError(Exception):
    """Base class for Clerk transport failures."""


class ClerkUserNotFound(ClerkError):
    """Clerk answered 404 for a well-formed id (or the id was malformed)."""


class ClerkUnavailable(ClerkError):
    """The request never got an answer: DNS, TLS, timeout, connection."""


class ClerkAPIError(ClerkError):
    """Clerk answered with an unexpected status or an unreadable body, or no key is set."""


def is_valid_user_id(user_id):
    """True when `user_id` is a well-formed Clerk id."""
    return isinstance(user_id, str) and USER_ID_RE.match(user_id) is not None


_jwks_clients = {}


def _trusted_key(token, url):
    """The signing key for `token` from the trusted key set at `url` (cached per URL). The URL
    comes from settings only, never from a token."""
    if url not in _jwks_clients:
        _jwks_clients[url] = jwt.PyJWKClient(url, cache_keys=True, timeout=5)
    return _jwks_clients[url].get_signing_key_from_jwt(token).key


def clerk_subject(token, key=None):
    """Verify a Clerk session token and return its user id (`sub`).

    Checks the RS256 signature against the trusted key set (or `key`, which tests pass), the
    issuer, that `exp`, `iat`, `nbf` are present, that `azp` is an allowed origin, that the session
    is not `pending`, and that `sub` is a Clerk user id. The audience is not checked (Clerk sets
    none). Any failure raises the 403 `Invalid Clerk session` (these routes have no auth scheme).
    """
    if not settings.CLERK_ISSUER or not settings.CLERK_AUTHORIZED_PARTIES:
        raise auth_failed({'detail': 'Clerk verification is not configured'}, False)
    try:
        token = str(token or '')
        claims = jwt.decode(
            token, key if key is not None else _trusted_key(token, settings.CLERK_JWKS_URL),
            algorithms=['RS256'], issuer=settings.CLERK_ISSUER,
            options={'require': ['exp', 'iat', 'nbf', 'iss', 'sub', 'azp'], 'verify_aud': False})
        if claims['azp'] not in settings.CLERK_AUTHORIZED_PARTIES or claims.get('sts') == 'pending':
            raise ValueError('Unapproved session')
        if not isinstance(claims['sub'], str) or not claims['sub'].startswith('user_'):
            raise ValueError('Invalid subject')
        return claims['sub']
    except Exception as error:  # any verification problem, including network errors fetching keys
        raise auth_failed({'detail': 'Invalid Clerk session'}, False) from error


def _verification_status(address):
    """The Clerk email status: "verified", "unverified" or ""."""
    return ((address or {}).get('verification') or {}).get('status') or ''


def parse_clerk_user(payload):
    """Reduce Clerk's user record to what onboarding needs. Email choice, most trusted first: the
    primary address, then any verified address, then the first listed."""
    addresses = payload.get('email_addresses') if isinstance(payload.get('email_addresses'), list) else []
    chosen = None
    if payload.get('primary_email_address_id'):
        chosen = next((a for a in addresses if a.get('id') == payload['primary_email_address_id']), None)
    if chosen is None:
        chosen = next((a for a in addresses if _verification_status(a) == 'verified'),
                      addresses[0] if addresses else {})
    return {
        'id': payload.get('id') or '',
        'email': chosen.get('email_address') or '',
        'email_verified': _verification_status(chosen) == 'verified',
        'username': payload.get('username') or '',
        'first_name': payload.get('first_name') or '',
        'last_name': payload.get('last_name') or '',
    }


def _call(method, user_id):
    """Call `/users/<id>` on the Clerk Backend API; returns `(status, body)`."""
    url = f'{settings.CLERK_API_BASE.rstrip("/")}/users/{quote(user_id, safe="")}'
    try:
        return http.request(url, method, {'Authorization': f'Bearer {settings.CLERK_SECRET_KEY}',
                                          'Accept': 'application/json'}, None, settings.CLERK_TIMEOUT)
    except OSError as error:
        raise ClerkUnavailable(f'Could not reach Clerk: {error}') from error


def fetch_clerk_user(user_id):
    """Fetch a Clerk user by id.

    Raises `ClerkUserNotFound` (404 or malformed id; no network call for a malformed id),
    `ClerkUnavailable` (no answer), or `ClerkAPIError` (no key, other status, unreadable body).
    Error messages never include the response body or the key; the body is logged instead."""
    if not is_valid_user_id(user_id):
        raise ClerkUserNotFound('Malformed Clerk user id.')
    if not settings.CLERK_SECRET_KEY:
        raise ClerkAPIError('CLERK_SECRET_KEY is not configured.')
    status, body = _call('GET', user_id)
    if not 200 <= status < 300:
        logger.warning('Clerk refused GET /users/<id> (HTTP %s): %s', status, body)
        if status == 404:
            raise ClerkUserNotFound('No such Clerk user.')
        raise ClerkAPIError(f'Clerk returned HTTP {status}.')
    try:
        payload = json.loads(body)
    except ValueError as error:
        raise ClerkAPIError('Clerk returned a non-JSON body.') from error
    if not isinstance(payload, dict):
        raise ClerkAPIError('Clerk returned an unexpected body.')
    return parse_clerk_user(payload)


def delete_clerk_user(user_id):
    """Delete a user from Clerk (`DELETE /users/{id}`), used when a player deletes their account.
    A 404 means the user is already gone. Returns 'deleted' or 'already_gone'; raises
    `ClerkUnavailable` or `ClerkAPIError` so the caller keeps the id queued and retries later."""
    if not is_valid_user_id(user_id):
        return 'already_gone'  # a malformed id can never exist in Clerk
    if not settings.CLERK_SECRET_KEY:
        raise ClerkAPIError('CLERK_SECRET_KEY is not configured.')
    status, body = _call('DELETE', user_id)
    if status == 404:
        return 'already_gone'
    if not 200 <= status < 300:
        logger.warning('Clerk refused DELETE /users/<id> (HTTP %s): %s', status, body)
        raise ClerkAPIError(f'Clerk returned HTTP {status}.')
    return 'deleted'
