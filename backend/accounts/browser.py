"""Browser sign-in for the desktop game (a device-code style flow), under `/api/auth/browser-*`.

1. The game calls `browser-start` and gets a public `session_id`, a private `secret` (returned
   once, stored only as a SHA-256 hash) and an `auth_url` on the website. The secret is never put
   in the URL.
2. The website signs the player in (Clerk, or the API's own token after onboarding) and calls
   `browser-confirm` with the public id. That binds one account to the request, once.
3. The game polls `browser-poll` with its secret. The first poll after approval gets the tokens and
   profile; the request is then spent. `browser-cancel` ends it early.

Requests live 15 minutes. Every response carries `Cache-Control: no-store`. These routes ignore the
website's own Bearer token except as `browser-confirm`'s fallback proof, and are limited per client
IP. Confirm, poll and cancel lock the request row (`SELECT ... FOR UPDATE`) so they cannot
interleave.
"""
import hashlib
import hmac
import secrets
import uuid
from datetime import timedelta
from urllib.parse import urlencode

from django.conf import settings
from django.db import transaction
from django.utils import timezone
from rest_framework.response import Response

from . import clerk, tokens
from .auth import user_from_request
from .base import ApiView, body_of
from .models import BrowserSession, User
from .throttles import BrowserThrottle
from .twofactor import is_uuid


def sha256_hex(value):
    """SHA-256 hex of a secret or token; the plain value is never stored."""
    return hashlib.sha256(value.encode('utf-8')).hexdigest()


def live_request(data, private_check=False):
    """Lock and return a live request, or None. Must run inside `transaction.atomic()`.

    Not live: malformed id, no row, an old row with no secret, past expiry, already redeemed or
    cancelled. With `private_check`, the caller's `secret` (a string of at most 128 characters)
    must also hash to the stored value."""
    session_id = data.get('session_id')
    if not is_uuid(str(session_id if session_id is not None else '')):
        return None
    row = BrowserSession.objects.select_for_update().filter(session_id=str(session_id)).first()
    if (row is None or not row.secret_hash or row.expires_at is None or row.expires_at <= timezone.now()
            or row.consumed_at or row.cancelled_at):
        return None
    if private_check:
        secret = data.get('secret', '')
        if not isinstance(secret, str) or len(secret) > 128:
            return None
        if not hmac.compare_digest(sha256_hex(secret).encode(), row.secret_hash.encode()):
            return None
    return row


class BrowserView(ApiView):
    """Base: anonymous, throttled per IP, never cached."""

    early_throttle_classes = (BrowserThrottle,)

    def finalize_response(self, request, response, *args, **kwargs):
        response = super().finalize_response(request, response, *args, **kwargs)
        # Keep device secrets and tokens out of browser and proxy caches, including on errors.
        response['Cache-Control'] = 'no-store'
        response['Pragma'] = 'no-cache'
        return response


def _expired():
    return Response({'error': 'request_expired'}, status=410)


class BrowserStartView(BrowserView):
    """POST browser-start/: create a 15-minute request; the secret is returned this once only."""

    def post(self, request):
        data = body_of(request)
        intent = data.get('intent', 'login')
        locale = data.get('locale', 'en-US')
        if intent not in ('login', 'signup') or not isinstance(locale, str) or len(locale) > 32:
            return Response({'error': 'invalid_request'}, status=400)
        secret = secrets.token_urlsafe(32)
        row = BrowserSession.objects.create(
            session_id=uuid.uuid4(), secret_hash=sha256_hex(secret), intent=intent, locale=locale,
            expires_at=timezone.now() + timedelta(minutes=15))
        query = urlencode({'session_id': str(row.session_id), 'intent': intent, 'locale': locale})
        return Response({
            'session_id': str(row.session_id), 'secret': secret, 'expires_at': row.expires_at,
            'auth_url': f"{settings.FRONTEND_URL.rstrip('/')}/auth/browser-confirm?{query}",
        })


class BrowserConfirmView(BrowserView):
    """POST browser-confirm/: approve a request for one account. Proof is a verified Clerk token
    (`clerk_token`) for an onboarded account, or else the website's own Bearer token. A Clerk user
    with no game profile gets 409 onboarding_required."""

    def post(self, request):
        data = body_of(request)
        if data.get('clerk_token'):
            subject = clerk.clerk_subject(data['clerk_token'])
            user = User.objects.filter(clerk_user_id=subject, is_active=True).first()
            if user is None:
                return Response({'error': 'onboarding_required'}, status=409)
        else:
            user = user_from_request(request, False)
            if user is None:
                return Response({'detail': 'Sign in to approve this request'}, status=403)
        with transaction.atomic():
            row = live_request(data)
            if row is None:
                outcome = 'expired'
            elif row.is_authorized:
                outcome = 'already'
            else:
                BrowserSession.objects.filter(pk=row.pk).update(user=user, is_authorized=True)
                outcome = 'ok'
        if outcome == 'expired':
            return _expired()
        if outcome == 'already':
            return Response({'error': 'already_authorized'}, status=409)
        return Response({'status': 'authorized'})


class BrowserPollView(BrowserView):
    """POST browser-poll/: pending, or (once) the tokens and profile."""

    def post(self, request):
        with transaction.atomic():
            row = live_request(body_of(request), True)
            if row is None:
                return _expired()
            if not row.is_authorized or not row.user_id:
                return Response({'status': 'pending'})
            user = User.objects.filter(pk=row.user_id).first()
            if user is None or not user.is_active:
                return Response({'error': 'inactive_account'}, status=403)
            spent = BrowserSession.objects.filter(pk=row.pk, consumed_at__isnull=True,
                                                  cancelled_at__isnull=True).update(consumed_at=timezone.now())
            if spent != 1:
                return _expired()
            pair = tokens.issue_token_pair(user.id)
            return Response({'access': pair['access'], 'refresh': pair['refresh'], 'user': user.profile()})


class BrowserCancelView(BrowserView):
    """POST browser-cancel/: end a pending or approved request (needs the secret)."""

    def post(self, request):
        with transaction.atomic():
            row = live_request(body_of(request), True)
            if row is None:
                return _expired()
            BrowserSession.objects.filter(pk=row.pk).update(cancelled_at=timezone.now())
        return Response({'status': 'cancelled'})
