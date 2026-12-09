"""Access and refresh tokens (HS256 JWTs) shaped like the simplejwt tokens they replace.

Claims: `token_type` ("access" or "refresh"), `exp`, `iat`, `jti` and `user_id` (a string, as
simplejwt 5.5 writes it). Access tokens last 1 hour and refresh tokens 7 days.

Refresh tokens are single use (owner decision, 2026-11-15). Every refresh token's `jti` and
sign-in `family` are stored in `accounts_refreshtoken`; redeeming one spends it and stores its
successor in one transaction, and replaying a spent token revokes the whole family. Rows are
deleted a day after they expire (`purge_expired`). Tokens are signed with `JWT_SIGNING_KEY`.
"""
import time
import uuid
from datetime import timedelta

import jwt
from django.conf import settings
from django.db import transaction
from django.utils import timezone

from .errors import ApiError
from .models import BrowserSession, PendingRegistration, RefreshToken, TwoFactorCode, User

ALG = 'HS256'


class InvalidToken(Exception):
    """The token is malformed, wrongly signed, of the wrong type, or otherwise unusable."""


class ExpiredToken(InvalidToken):
    """The token's signature is fine but its lifetime has passed."""


def _sign(token_type, user_id, ttl, jti):
    """Sign one token."""
    now = int(time.time())
    claims = {'token_type': token_type, 'user_id': str(user_id), 'iat': now, 'exp': now + ttl,
              'jti': str(jti)}
    return jwt.encode(claims, settings.JWT_SIGNING_KEY, algorithm=ALG)


def issue_token_pair(user_id, family=None):
    """Issue an access and refresh token pair and record the refresh token.

    Every refresh token belongs to a family: one sign-in and all the tokens rotated from it. A new
    sign-in starts a new family; `rotate_refresh_token` passes the old family on.
    Returns `{'access': ..., 'refresh': ...}`."""
    refresh_jti = uuid.uuid4()
    RefreshToken.objects.create(
        jti=refresh_jti, user_id=user_id, family=family or uuid.uuid4(),
        expires_at=timezone.now() + timedelta(seconds=settings.REFRESH_TOKEN_TTL_SECONDS))
    return {
        'access': _sign('access', user_id, settings.ACCESS_TOKEN_TTL_SECONDS, uuid.uuid4()),
        'refresh': _sign('refresh', user_id, settings.REFRESH_TOKEN_TTL_SECONDS, refresh_jti),
    }


def revoke_all_refresh_tokens(user_id):
    """Revoke every unused refresh token of a user (after 2FA is switched off or the email
    changes). Access tokens already issued stay valid until they expire (at most 1 hour)."""
    with transaction.atomic():
        list(User.objects.select_for_update().filter(pk=user_id).values_list('pk', flat=True))
        return RefreshToken.objects.filter(user_id=user_id, used_at__isnull=True).update(used_at=timezone.now())


def purge_expired():
    """Delete rows nobody can use any more: refresh tokens expired over a day ago, 2FA codes older
    than a day, and browser sign-in requests that expired over a day ago and are not linked to a
    pending registration. Returns a dict of counts. Run hourly by `manage.py serve`."""
    cutoff = timezone.now() - timedelta(days=1)
    tokens = RefreshToken.objects.filter(expires_at__lt=cutoff).delete()[0]
    codes = TwoFactorCode.objects.filter(created_at__lt=cutoff).delete()[0]
    linked = PendingRegistration.objects.exclude(browser_session__isnull=True).values('browser_session_id')
    sessions = BrowserSession.objects.filter(expires_at__lt=cutoff).exclude(id__in=linked).delete()[0]
    return {'refresh_tokens': tokens, 'codes': codes, 'browser_sessions': sessions}


def verify(token, token_type):
    """Check a token's signature, lifetime and type; return its claims.
    Raises `ExpiredToken` or `InvalidToken`."""
    try:
        claims = jwt.decode(token, settings.JWT_SIGNING_KEY, algorithms=[ALG],
                            options={'require': ['exp', 'jti']})
    except jwt.ExpiredSignatureError as error:
        raise ExpiredToken() from error
    except jwt.PyJWTError as error:
        raise InvalidToken() from error
    if (claims.get('token_type') != token_type or not isinstance(claims.get('user_id'), str)
            or not isinstance(claims.get('jti'), str)):
        raise InvalidToken()
    return claims


def user_id_from_access_token(token, route_has_auth=True):
    """The user id in an access token, or simplejwt's error body (401, or 403 on routes with no
    authentication classes)."""
    try:
        claims = verify(token, 'access')
        return int(claims['user_id'])
    except (InvalidToken, ValueError) as error:
        message = 'Token is expired' if isinstance(error, ExpiredToken) else 'Token is invalid'
        body = {'detail': 'Given token not valid for any token type', 'code': 'token_not_valid',
                'messages': [{'token_class': 'AccessToken', 'token_type': 'access', 'message': message}]}
        raise ApiError(401 if route_has_auth else 403, body,
                       {'WWW-Authenticate': 'Bearer realm="api"'} if route_has_auth else {}) from error


def rotate_refresh_token(token):
    """Redeem a refresh token once and return a new pair (rotation).

    Inside one transaction the account row is locked, the token is spent and its successor stored,
    so a failure in between changes nothing. Replaying a token that was already used means it was
    copied: the whole family is revoked, so whoever holds the newer tokens is signed out too, and
    the request gets 401. An inactive user's token is refused (2026-11-15 EGM review, issue 6)."""
    def refused(detail):
        return ApiError(401, {'detail': detail, 'code': 'token_not_valid'},
                        {'WWW-Authenticate': 'Bearer realm="api"'})
    try:
        claims = verify(token, 'refresh')
        user_id = int(claims['user_id'])
        jti = uuid.UUID(claims['jti'])
    except (InvalidToken, ValueError) as error:
        raise refused('Token is expired' if isinstance(error, ExpiredToken) else 'Token is invalid') from error
    with transaction.atomic():
        # A token-row lock cannot serialize replay of an ancestor against rotation of its child.
        # Lock the account first (revoke-all takes the same lock) before reading family state.
        list(User.objects.select_for_update().filter(pk=user_id).values_list('pk', flat=True))
        row = (RefreshToken.objects.select_for_update().select_related('user').filter(jti=jti).first())
        if row is None or row.expires_at <= timezone.now() or not row.user.is_active:
            row = None
        elif row.used_at is not None:
            RefreshToken.objects.filter(family=row.family, used_at__isnull=True).update(used_at=timezone.now())
            row = None
        else:
            row.used_at = timezone.now()
            row.save(update_fields=['used_at'])
            return issue_token_pair(row.user_id, row.family)
    raise refused('Token is invalid')
