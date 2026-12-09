"""Database models for the accounts API.

Table and column names match the tables the Express version used (and the Django 1.x version
before it), so an existing database keeps working: run `python manage.py migrate --fake-initial`
once against it. A fresh database is created by the normal migrations.

Foreign keys are declared with Django's `on_delete`, which Django applies in Python, not in the
database; account deletion (`accounts/account_deletion.py`) also deletes children explicitly so
it behaves the same on databases made either way.
"""
import unicodedata

from django.contrib.auth.base_user import AbstractBaseUser, BaseUserManager
from django.db import models
from django.utils import timezone


class UserManager(BaseUserManager):
    """Creates users with a normalised username and email."""

    def create_user(self, username, email='', password=None, **extra):
        """Create and save a user; `password=None` stores an unusable password (Clerk accounts)."""
        user = self.model(username=self.model.normalize_username(username),
                          email=self.normalize_email(email), **extra)
        user.set_password(password)
        user.save(using=self._db)
        return user


class User(AbstractBaseUser):
    """A player account. Password accounts have a PBKDF2 hash; Clerk-owned ones an unusable one."""

    username = models.CharField(max_length=150, unique=True)
    first_name = models.CharField(max_length=150, blank=True, default='')
    last_name = models.CharField(max_length=150, blank=True, default='')
    email = models.EmailField(max_length=254, unique=True)
    is_superuser = models.BooleanField(default=False)
    is_staff = models.BooleanField(default=False)
    is_active = models.BooleanField(default=True)
    date_joined = models.DateTimeField(default=timezone.now)
    profile_picture = models.TextField(blank=True, default='')
    is_2fa_enabled = models.BooleanField(default=False)
    country = models.CharField(max_length=100, null=True, blank=True)
    phone_number = models.CharField(max_length=20, null=True, blank=True)
    clerk_user_id = models.CharField(max_length=64, null=True, blank=True, unique=True)
    date_of_birth = models.DateField(null=True, blank=True)

    objects = UserManager()
    USERNAME_FIELD = 'username'
    REQUIRED_FIELDS = ['email']

    class Meta:
        db_table = 'accounts_user'

    @classmethod
    def normalize_username(cls, username):
        """Unicode NFKC, so look-alike forms of a name collapse to one."""
        return unicodedata.normalize('NFKC', username)

    #: Public profile fields returned by every sign-in route.
    PROFILE_FIELDS = ('id', 'username', 'email', 'first_name', 'last_name', 'profile_picture',
                      'is_2fa_enabled', 'phone_number', 'country')

    def profile(self):
        """The profile JSON every sign-in route returns."""
        return {field: getattr(self, field) for field in self.PROFILE_FIELDS}


class BrowserSession(models.Model):
    """A game browser sign-in request (device-code style, 15 minutes)."""

    session_id = models.UUIDField(unique=True)
    created_at = models.DateTimeField(default=timezone.now)
    is_authorized = models.BooleanField(default=False)
    user = models.ForeignKey(User, null=True, blank=True, on_delete=models.CASCADE)
    secret_hash = models.CharField(max_length=64, blank=True, default='')
    expires_at = models.DateTimeField(null=True, blank=True)
    consumed_at = models.DateTimeField(null=True, blank=True)
    cancelled_at = models.DateTimeField(null=True, blank=True)
    intent = models.CharField(max_length=8, default='login')
    locale = models.CharField(max_length=32, default='en-US')

    class Meta:
        db_table = 'accounts_browsersession'


class PendingRegistration(models.Model):
    """A Clerk user who has been emailed an onboarding link but has no game account yet."""

    clerk_user_id = models.CharField(max_length=64, unique=True)
    email = models.EmailField(max_length=254)
    token_hash = models.CharField(max_length=64, unique=True)
    first_name = models.CharField(max_length=150, blank=True, default='')
    last_name = models.CharField(max_length=150, blank=True, default='')
    clerk_username = models.CharField(max_length=150, blank=True, default='')
    request_ip = models.GenericIPAddressField(null=True, blank=True)
    sent_count = models.PositiveIntegerField(default=0)
    created_at = models.DateTimeField(default=timezone.now)
    last_sent_at = models.DateTimeField()
    expires_at = models.DateTimeField()
    completed_at = models.DateTimeField(null=True, blank=True)
    browser_session = models.ForeignKey(BrowserSession, null=True, blank=True, on_delete=models.SET_NULL)

    class Meta:
        db_table = 'accounts_pendingregistration'


class TwoFactorCode(models.Model):
    """An emailed six-digit code. Only the newest per user, purpose and session counts."""

    user = models.ForeignKey(User, on_delete=models.CASCADE)
    code = models.CharField(max_length=6)
    created_at = models.DateTimeField(default=timezone.now)
    is_verified = models.BooleanField(default=False)
    purpose = models.CharField(max_length=20)
    session_id = models.UUIDField(null=True, blank=True)
    attempts = models.IntegerField(default=0)

    class Meta:
        db_table = 'accounts_twofactorcode'


class RefreshToken(models.Model):
    """A refresh token's id and sign-in family; single use, replay revokes the family."""

    jti = models.UUIDField(unique=True)
    user = models.ForeignKey(User, on_delete=models.CASCADE)
    created_at = models.DateTimeField(default=timezone.now)
    expires_at = models.DateTimeField(db_index=True)
    used_at = models.DateTimeField(null=True, blank=True)
    family = models.UUIDField(db_index=True)

    class Meta:
        db_table = 'accounts_refreshtoken'


class ClerkDeletion(models.Model):
    """A Clerk identity waiting to be deleted after its account was deleted (retried hourly)."""

    clerk_user_id = models.CharField(max_length=64, primary_key=True)
    attempts = models.IntegerField(default=0)
    queued_at = models.DateTimeField(default=timezone.now)
    next_attempt_at = models.DateTimeField(default=timezone.now, db_index=True)
    last_error = models.TextField(null=True, blank=True)

    class Meta:
        db_table = 'accounts_clerkdeletion'
