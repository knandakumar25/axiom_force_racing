"""Sign in with an Epic account, link it to an existing racing account, or delete it.

All three routes take `id_token`, an Epic Account Services ID token from the game.
"""
import secrets
import uuid

from django.db import IntegrityError, transaction
from rest_framework.response import Response

from accounts import tokens
from accounts.account_deletion import delete_account
from accounts.auth import user_from_request
from accounts.base import body_of
from accounts.browser import BrowserView
from accounts.models import User

from .models import EpicIdentity
from .verify import epic_subject


def _signed_in(identity):
    """The tokens, profile and link state for an identity's account."""
    pair = tokens.issue_token_pair(identity.user_id)
    return Response({'access': pair['access'], 'refresh': pair['refresh'],
                     'user': identity.user.profile(), 'linked': not identity.created_account})


def _locked_identity(subject):
    """The identity row for an Epic account, locked for this transaction, or None."""
    return EpicIdentity.objects.select_for_update().filter(epic_account_id=subject).first()


def _create_account(subject):
    """Make a racing account for a new Epic player.

    The name is generic so a real name never reaches the public leaderboard. The address is a
    placeholder in the reserved `.invalid` domain because the user table requires a unique one.
    """
    user = User.objects.create_user(f'Driver-{secrets.token_hex(4)}', f'{uuid.uuid4().hex}@epic.invalid')
    return EpicIdentity.objects.create(user=user, epic_account_id=subject, created_account=True)


class EpicSignInView(BrowserView):
    """POST epic/: sign in, creating the racing account the first time."""

    def post(self, request):
        subject = epic_subject(body_of(request).get('id_token'))
        with transaction.atomic():
            identity = _locked_identity(subject)
            if identity is None:
                try:
                    with transaction.atomic():
                        identity = _create_account(subject)
                except IntegrityError:
                    # Another request for the same Epic account got there first.
                    identity = _locked_identity(subject)
                    if identity is None:
                        raise
            if not identity.user.is_active:
                return Response({'error': 'inactive_account'}, status=403)
            return _signed_in(identity)


class EpicLinkView(BrowserView):
    """POST epic/link/ with the existing account's Bearer token: move the Epic account to it.

    An account that Epic sign-in made for this player is deleted, with its cloud saves; the game
    keeps records locally and uploads them again to the linked account.
    """

    def post(self, request):
        user = user_from_request(request, False)
        if user is None:
            return Response({'detail': 'Sign in to the account you want to link'}, status=403)
        subject = epic_subject(body_of(request).get('id_token'))
        try:
            return self._link(user, subject)
        except IntegrityError:
            # A request running at the same moment took the account or the identity.
            return Response({'error': 'try_again'}, status=409)

    @transaction.atomic
    def _link(self, user, subject):
        """Move or create the identity for `user` in one transaction."""
        identity = _locked_identity(subject)
        if identity is not None and identity.user_id == user.id:
            return _signed_in(identity)
        if EpicIdentity.objects.filter(user=user).exists():
            return Response({'error': 'account_already_linked'}, status=409)
        if identity is None:
            identity = EpicIdentity.objects.create(user=user, epic_account_id=subject)
        elif identity.created_account:
            old_user_id = identity.user_id
            identity.user = user
            identity.created_account = False
            identity.save(update_fields=['user', 'created_account'])
            delete_account(old_user_id)
        else:
            return Response({'error': 'epic_already_linked'}, status=409)
        return _signed_in(identity)


class EpicDeleteView(BrowserView):
    """POST epic/delete/ with `confirmation: "DELETE"`: delete an account that Epic sign-in made.

    Such an account has no mailbox, so the emailed-code deletion route cannot serve it. An account
    that was linked to an existing one is refused: it is deleted the usual way, from the website.
    """

    def post(self, request):
        data = body_of(request)
        subject = epic_subject(data.get('id_token'))
        if data.get('confirmation') != 'DELETE':
            return Response({'error': 'confirmation_required'}, status=400)
        with transaction.atomic():
            identity = _locked_identity(subject)
            if identity is None:
                return Response({'error': 'no_account'}, status=404)
            if not identity.created_account:
                return Response({'error': 'linked_account'}, status=409)
            delete_account(identity.user_id)
        return Response({'status': 'deleted'})
