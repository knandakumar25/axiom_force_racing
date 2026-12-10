"""The link between an Epic account and a racing account."""
from django.conf import settings
from django.db import models


class EpicIdentity(models.Model):
    """One Epic account, tied to one racing account.

    Deleting the user deletes this row (Django cascades it), so `accounts.account_deletion` needs
    no change.
    """

    user = models.OneToOneField(settings.AUTH_USER_MODEL, on_delete=models.CASCADE,
                                related_name='epic_identity')
    #: The `sub` claim of an Epic Account Services ID token.
    epic_account_id = models.CharField(max_length=64, unique=True)
    #: True while the racing account is one that Epic sign-in made itself. Only such an account may
    #: be removed when linking, or deleted with nothing but an Epic token.
    created_account = models.BooleanField(default=False)
    created_at = models.DateTimeField(auto_now_add=True)
