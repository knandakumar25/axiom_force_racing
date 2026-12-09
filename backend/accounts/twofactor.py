"""Emailed 6-digit sign-in codes (two-factor authentication).

- Codes come from a cryptographic random source.
- Only the newest code for a user and purpose (and login session) counts, and it allows five
  wrong guesses. On the sixth try it fails even when the code is right, so a code cannot be
  guessed by trying every value within its 10 minutes.
- The comparison takes the same time whether or not the code matches.
Codes are stored as plain text, which a 10-minute 6-digit code with a five-try limit makes
acceptable.
"""
import hmac
import secrets
import uuid
from datetime import timedelta

from django.conf import settings
from django.db import transaction
from django.db.models import F
from django.utils import timezone

from .errors import ApiError
from .models import TwoFactorCode, User

CODE_LIFETIME_MINUTES = 10


def generate_code():
    """Six digits, leading zeros kept."""
    return f'{secrets.randbelow(1_000_000):06d}'


def lock_user(user_id):
    """Take the account row lock that serializes code issuing, code checking, token rotation and
    deletion for one account. Must be called inside `transaction.atomic()`."""
    list(User.objects.select_for_update().filter(pk=user_id).values_list('pk', flat=True))


def create_code(user_id, purpose):
    """Store a new code; returns `(code, session_id)` (`session_id` is None unless `purpose` is
    `login`).

    Purposes: `opt_in` (turn 2FA on), `login`, `opt_out` (turn 2FA off), `email_change` and
    `delete_account`. At most `CODES_PER_USER_PER_15_MIN` codes per user and purpose are issued in
    15 minutes; more answers 429. Without this cap, logging in again would hand out a fresh code
    with five new tries every time, which defeats the five-try limit."""
    with transaction.atomic():
        lock_user(user_id)
        recent = TwoFactorCode.objects.filter(
            user_id=user_id, purpose=purpose,
            created_at__gt=timezone.now() - timedelta(minutes=15)).count()
        if recent >= settings.CODES_PER_USER_PER_15_MIN:
            raise ApiError(429, {'detail': 'Too many codes requested. Try again in 15 minutes.'},
                           {'Retry-After': '900'})
        code = generate_code()
        session_id = uuid.uuid4() if purpose == 'login' else None
        TwoFactorCode.objects.create(user_id=user_id, code=code, purpose=purpose, session_id=session_id)
        return code, session_id


def verify_code(user_id, code, purpose, session_id=None):
    """Check only the newest code; reject it if consumed, expired or out of tries. Its attempt
    count is raised and it is marked used when it matches. False for no code, expired, too many
    tries or mismatch."""
    given = str(code if code is not None else '').encode()
    with transaction.atomic():
        lock_user(user_id)
        rows = TwoFactorCode.objects.select_for_update().filter(user_id=user_id, purpose=purpose)
        if session_id is not None:
            rows = rows.filter(session_id=session_id)
        row = rows.order_by('-created_at', '-id').first()
        if (row is None or row.is_verified or row.attempts >= settings.TWO_FACTOR_MAX_ATTEMPTS
                or row.created_at <= timezone.now() - timedelta(minutes=CODE_LIFETIME_MINUTES)):
            return False
        match = hmac.compare_digest(row.code.encode(), given)
        TwoFactorCode.objects.filter(pk=row.pk).update(attempts=F('attempts') + 1, is_verified=match)
        return match


def is_uuid(value):
    """True when `value` looks like a UUID. Checked before a value is used as a uuid in a query,
    which would otherwise raise."""
    if not isinstance(value, str):
        return False
    try:
        uuid.UUID(value)
    except ValueError:
        return False
    return True
