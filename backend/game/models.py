"""Per-account game saves (owner decision, 2026-11-18). Table names match the Express version."""
from django.conf import settings
from django.db import models
from django.utils import timezone


class GameSlot(models.Model):
    """One campaign save slot. `revision` rises by one with every commit (conflict detection)."""

    user = models.ForeignKey(settings.AUTH_USER_MODEL, on_delete=models.CASCADE)
    character = models.TextField()
    current_level = models.IntegerField(default=1)
    total_score = models.BigIntegerField(default=0)
    collectables = models.IntegerField(default=0)
    created_at = models.DateTimeField(default=timezone.now)
    last_played = models.DateTimeField(default=timezone.now)
    revision = models.BigIntegerField(default=0)

    class Meta:
        db_table = 'game_slot'
        indexes = [models.Index(fields=['user', '-last_played'], name='game_slot_user_idx')]
        constraints = [
            models.CheckConstraint(condition=models.Q(current_level__gte=1, current_level__lte=99),
                                   name='game_slot_level_range'),
            models.CheckConstraint(condition=models.Q(total_score__gte=0), name='game_slot_score_min'),
            models.CheckConstraint(condition=models.Q(collectables__gte=0), name='game_slot_collectables_min'),
        ]


class GameSlotDoc(models.Model):
    """A per-slot document: `world`, `world:<cityId>` or `progression`."""

    pk = models.CompositePrimaryKey('slot', 'doc_key')
    slot = models.ForeignKey(GameSlot, on_delete=models.CASCADE)
    doc_key = models.TextField()
    schema_version = models.IntegerField(default=1)
    value = models.JSONField()

    class Meta:
        db_table = 'game_slot_doc'


class GameSlotReceipt(models.Model):
    """A retry-safe receipt: the same token can be committed only once per slot."""

    pk = models.CompositePrimaryKey('slot', 'token')
    slot = models.ForeignKey(GameSlot, on_delete=models.CASCADE)
    token = models.UUIDField()
    kind = models.TextField()
    value = models.JSONField()
    created_at = models.DateTimeField(default=timezone.now)

    class Meta:
        db_table = 'game_slot_receipt'


class GameAccountDoc(models.Model):
    """An account-wide document: settings, key bindings, prompt style, operative progression."""

    pk = models.CompositePrimaryKey('user', 'doc_key')
    user = models.ForeignKey(settings.AUTH_USER_MODEL, on_delete=models.CASCADE)
    doc_key = models.TextField()
    value = models.JSONField()
    updated_at = models.DateTimeField(default=timezone.now)

    class Meta:
        db_table = 'game_account_doc'
