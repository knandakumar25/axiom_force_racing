"""PBKDF2 password hashes in Django's format: `pbkdf2_sha256$<iterations>$<salt>$<base64 key>`.

Hashes made by earlier Django and Express versions verify unchanged, because the iteration count
is read from the stored string. At most `MAX_CONCURRENT_HASHES` hashes run at once, so a flood of
login attempts cannot occupy every worker thread with PBKDF2 work.
"""
import threading

from django.conf import settings
from django.contrib.auth.hashers import PBKDF2PasswordHasher, check_password, make_password
from django.utils.crypto import get_random_string

ALGORITHM = 'pbkdf2_sha256'
_slots = {}
_slots_lock = threading.Lock()


def _semaphore():
    """The semaphore for the current `MAX_CONCURRENT_HASHES` value (rebuilt when it changes)."""
    limit = max(1, settings.MAX_CONCURRENT_HASHES)
    with _slots_lock:
        if limit not in _slots:
            _slots[limit] = threading.BoundedSemaphore(limit)
        return _slots[limit]


def is_checkable(encoded):
    """True when `encoded` is a well-formed pbkdf2_sha256 hash that `check` can verify."""
    parts = (encoded or '').split('$')
    if len(parts) != 4 or parts[0] != ALGORITHM:
        return False
    try:
        return int(parts[1]) >= 1
    except ValueError:
        return False


def make(password):
    """Hash `password` with a fresh salt at `PASSWORD_ITERATIONS`; None gives an unusable hash
    (a Clerk-owned account has no password)."""
    if password is None:
        return make_password(None)
    with _semaphore():
        hasher = PBKDF2PasswordHasher()
        return hasher.encode(password, get_random_string(22), settings.PASSWORD_ITERATIONS)


def check(password, encoded):
    """Constant-time check of `password` against a stored hash; False for anything unusable."""
    if not is_checkable(encoded):
        return False
    with _semaphore():
        return check_password(password, encoded)


_decoy = None


def decoy():
    """A real hash, made once, checked whenever there is no usable stored hash (unknown user,
    Clerk-only account, malformed hash) so every failed login takes as long as a wrong password
    and timing does not reveal which usernames exist (2026-11-15 EGM review, issue 7)."""
    global _decoy
    if _decoy is None or _decoy[0] != settings.PASSWORD_ITERATIONS:
        _decoy = (settings.PASSWORD_ITERATIONS, make('not-a-real-password'))
    return _decoy[1]
