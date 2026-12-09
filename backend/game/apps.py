"""App configuration for per-account game saves."""
from django.apps import AppConfig


class GameConfig(AppConfig):
    """Game saves: slots, slot documents, retry receipts and account-wide documents."""

    name = 'game'
    default_auto_field = 'django.db.models.BigAutoField'
