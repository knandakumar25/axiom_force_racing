"""Checks Epic Account Services ID tokens.

The key-set address and issuer come from Epic's discovery document
(`https://api.epicgames.dev/epic/oauth/v2/.well-known/openid-configuration`, read 2026-12-10).
"""
import re

import jwt
from django.conf import settings

from accounts.errors import auth_failed

JWKS_URL = 'https://api.epicgames.dev/epic/oauth/v2/.well-known/jwks.json'
#: Epic documents both a v1 and a v2 issuer under this path; the trailing slash keeps look-alike
#: hosts out.
ISSUER_PREFIX = 'https://api.epicgames.dev/epic/oauth/'
_SUBJECT = re.compile(r'[0-9a-fA-F]{16,64}\Z')
_jwks_client = None


def _trusted_key(token):
    """Epic's public key for `token`, from the cached key set. The address is fixed here and never
    taken from the token."""
    global _jwks_client
    if _jwks_client is None:
        _jwks_client = jwt.PyJWKClient(JWKS_URL, cache_keys=True, timeout=5)
    return _jwks_client.get_signing_key_from_jwt(token).key


def epic_subject(token):
    """Verify an Epic ID token and return the Epic account id.

    Checks the RS256 signature, that the audience is our client id (`EPIC_CLIENT_ID`), the issuer,
    and that the token has not expired. Any failure raises a 403; with no client id configured,
    every token is refused.
    """
    if not settings.EPIC_CLIENT_ID:
        raise auth_failed({'detail': 'Epic sign-in is not configured'}, False)
    try:
        if not isinstance(token, str) or len(token) > 4096:
            raise ValueError('No token')
        claims = jwt.decode(token, _trusted_key(token), algorithms=['RS256'],
                            audience=settings.EPIC_CLIENT_ID,
                            options={'require': ['exp', 'iat', 'iss', 'sub', 'aud']})
        if not str(claims['iss']).startswith(ISSUER_PREFIX):
            raise ValueError('Unknown issuer')
        if not isinstance(claims['sub'], str) or not _SUBJECT.match(claims['sub']):
            raise ValueError('Invalid subject')
        return claims['sub']
    except Exception as error:  # any verification problem, including failing to fetch the keys
        raise auth_failed({'detail': 'Invalid Epic token'}, False) from error
