"""App configuration for the accounts app."""
from django.apps import AppConfig


class AccountsConfig(AppConfig):
    """Accounts: users, tokens, 2FA codes, browser sign-in, onboarding and account deletion."""

    name = 'accounts'
    default_auto_field = 'django.db.models.BigAutoField'
