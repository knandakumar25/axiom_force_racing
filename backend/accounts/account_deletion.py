"""Player account deletion (owner decision, 2026-11-18; Apple and Google require it for any app
that lets people create an account).

`delete_account` removes the account and every row that belongs to it in one transaction: refresh
tokens, 2FA codes, browser sign-in requests, pending registrations made with the same Clerk id or
email, game saves, and the user row. Child rows are deleted explicitly rather than relying on ON
DELETE CASCADE, because a database first made by Django or Express may have foreign keys with no
ON DELETE action. The user row is locked first, the same lock refresh-token rotation takes, so a
refresh racing the deletion either finishes first or finds no user.

The player's Clerk identity is deleted too. Its id is queued in `accounts_clerkdeletion` inside the
same transaction, so it cannot be lost; `process_clerk_deletions` then calls Clerk (once right
after the request, then from the hourly cleanup) and removes the row when Clerk confirms.
"""
import logging
from datetime import timedelta

from django.db import transaction
from django.db.models import F, Q
from django.utils import timezone

from game.models import GameAccountDoc, GameSlot, GameSlotDoc, GameSlotReceipt

from . import clerk
from .models import (BrowserSession, ClerkDeletion, PendingRegistration, RefreshToken, TwoFactorCode,
                     User)

logger = logging.getLogger(__name__)
#: Retry delays after each failed Clerk attempt: 1 hour, 6 hours, then daily.
RETRY_DELAYS_HOURS = [1, 6, 24]
#: Stop retrying after this many days; the row stays for the owner to resolve.
CLERK_RETRY_DAYS = 14


def delete_account(user_id):
    """Delete one account and everything linked to it.

    Returns `{'deleted': bool, 'email': str | None, 'clerk_user_id': str | None}`; `deleted` is
    False when the account was already gone."""
    with transaction.atomic():
        user = User.objects.select_for_update().filter(pk=user_id).first()
        if user is None:
            return {'deleted': False, 'email': None, 'clerk_user_id': None}
        RefreshToken.objects.filter(user=user).delete()
        TwoFactorCode.objects.filter(user=user).delete()
        # Pending registrations hold the same person's name, email and sign-in IP.
        matches = Q(email__iexact=user.email) | Q(
            browser_session_id__in=BrowserSession.objects.filter(user=user).values('id'))
        if user.clerk_user_id:
            matches |= Q(clerk_user_id=user.clerk_user_id)
        PendingRegistration.objects.filter(matches).delete()
        BrowserSession.objects.filter(user=user).delete()
        # Game saves: children first, so this also works without ON DELETE CASCADE.
        slots = GameSlot.objects.filter(user=user).values('id')
        GameSlotReceipt.objects.filter(slot_id__in=slots).delete()
        GameSlotDoc.objects.filter(slot_id__in=slots).delete()
        GameSlot.objects.filter(user=user).delete()
        GameAccountDoc.objects.filter(user=user).delete()
        if user.clerk_user_id:
            ClerkDeletion.objects.update_or_create(clerk_user_id=user.clerk_user_id,
                                                   defaults={'next_attempt_at': timezone.now()})
        email, clerk_user_id = user.email, user.clerk_user_id
        user.delete()
    return {'deleted': True, 'email': email, 'clerk_user_id': clerk_user_id}


def process_clerk_deletions(only_id=None):
    """Try every due queued Clerk deletion (or just `only_id`). Success, or Clerk saying the user is
    already gone, removes the row; a failure counts an attempt and schedules the next one. Rows
    older than `CLERK_RETRY_DAYS` are no longer tried and are reported in `stuck`.
    Returns `{'deleted': n, 'failed': n, 'stuck': n}`."""
    now = timezone.now()
    due = ClerkDeletion.objects.filter(next_attempt_at__lte=now,
                                       queued_at__gt=now - timedelta(days=CLERK_RETRY_DAYS))
    if only_id is not None:
        due = due.filter(clerk_user_id=only_id)
    deleted = failed = 0
    for row in due.order_by('next_attempt_at')[:100]:
        try:
            clerk.delete_clerk_user(row.clerk_user_id)
            ClerkDeletion.objects.filter(clerk_user_id=row.clerk_user_id).delete()
            deleted += 1
        except Exception as error:
            failed += 1
            hours = RETRY_DELAYS_HOURS[min(row.attempts, len(RETRY_DELAYS_HOURS) - 1)]
            ClerkDeletion.objects.filter(clerk_user_id=row.clerk_user_id).update(
                attempts=F('attempts') + 1, last_error=str(error)[:500],
                next_attempt_at=timezone.now() + timedelta(hours=hours))
            logger.warning('Clerk deletion for a deleted account failed (attempt %s): %s', row.attempts + 1, error)
    stuck = ClerkDeletion.objects.filter(queued_at__lte=now - timedelta(days=CLERK_RETRY_DAYS)).count()
    return {'deleted': deleted, 'failed': failed, 'stuck': stuck}
