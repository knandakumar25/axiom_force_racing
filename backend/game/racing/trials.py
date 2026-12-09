"""Drift Circuit rules for the generic save store (`game/saves.py`).

The game keeps one slot per account, named `drift_circuit`, holding one document per circuit layout
revision. The slot name, key pattern and record field names are a contract with the game client
(`RacingApiClient`, `TrialRecord`) and with rows already stored.
"""
import math
import re

from django.db import connection, transaction

from accounts.errors import ApiError
from accounts.twofactor import lock_user

from ..models import GameSlot
from .floors import MIN_TOTAL_SECONDS

#: Stable `game_slot.character` value of the Drift Circuit slot.
RACING_SLOT = 'drift_circuit'

#: Versioned document keys for personal bests, e.g. `trial_stratos_docks_r2`.
TRIAL_DOC_KEY = re.compile(r'^trial_[a-z0-9]+(?:_[a-z0-9]+)*_r[1-9][0-9]{0,9}\Z')

_CIRCUIT = re.compile(r'^[a-z0-9]+(?:-[a-z0-9]+)*\Z')


def _number(value):
    """True for a finite real number (a bool is not one)."""
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(value)


def validate_trial_record(doc):
    """Check that a version-one record describes the circuit revision named by its storage key.

    `doc` is a validated commit document `{key, schemaVersion, value}`. Raises a 400 `ApiError`
    when the record and key disagree or a time is not plausible."""
    value, key = doc['value'], doc['key']
    revision = value.get('Revision') if isinstance(value, dict) else None
    ok = (doc.get('schemaVersion', 1) == 1 and isinstance(value, dict) and value.get('Version') == 1
          and isinstance(value.get('Circuit'), str) and _CIRCUIT.match(value['Circuit'])
          and isinstance(revision, int) and not isinstance(revision, bool) and 1 <= revision <= 2_147_483_647
          and key == f"trial_{value['Circuit'].replace('-', '_')}_r{revision}"
          and _number(value.get('BestLap')) and value['BestLap'] > 0
          and _number(value.get('BestTotal')) and value['BestTotal'] > value['BestLap']
          and value['BestTotal'] >= MIN_TOTAL_SECONDS.get(key, 0))
    if not ok:
        raise ApiError(400, {'detail': 'A trial document must contain version-one best times for its circuit revision.'})


def merge_trial_record(current, incoming):
    """Keep each best independently. The fastest total owns every field describing that run.

    `current` is the stored record or None; `incoming` is the validated record from the game.
    Returns the record to store."""
    if not current:
        return incoming
    fastest = incoming if incoming['BestTotal'] < current['BestTotal'] else current
    return {**fastest, 'BestLap': min(current['BestLap'], incoming['BestLap'])}


def trial_leaderboard(key, limit=50):
    """The public board of one circuit layout: each active account's fastest three-lap total,
    fastest first. Times are reported by the game and are not verified; totals too quick to have
    been driven are left out, including any stored before they were refused. Only usernames and
    times are returned. Raises 400 when `key` is not one trial document key."""
    if not isinstance(key, str) or not TRIAL_DOC_KEY.match(key):
        raise ApiError(400, {'detail': 'Name one circuit layout, such as trial_stratos_docks_r2.'})
    with connection.cursor() as cursor:
        cursor.execute(
            """SELECT u.username, min((d.value->>'BestTotal')::double precision) AS best
                 FROM game_slot_doc d
                 JOIN game_slot s ON s.id = d.slot_id
                 JOIN accounts_user u ON u.id = s.user_id
                WHERE d.doc_key = %s AND s.character = %s AND u.is_active
                  AND (d.value->>'BestTotal')::double precision >= %s
                GROUP BY u.id, u.username
                ORDER BY best, u.username
                LIMIT %s""", [key, RACING_SLOT, MIN_TOTAL_SECONDS.get(key, 0), limit])
        rows = cursor.fetchall()
    return [{'rank': i + 1, 'username': name, 'time': best} for i, (name, best) in enumerate(rows)]


def find_or_create_racing_slot(user_id):
    """The account's Drift Circuit slot, created on first use (the oldest one if an earlier client
    made several). Locks the account row so two first uploads cannot create two slots."""
    with transaction.atomic():
        lock_user(user_id)
        row = GameSlot.objects.filter(user_id=user_id, character=RACING_SLOT).order_by('id').first()
        return row or GameSlot.objects.create(user_id=user_id, character=RACING_SLOT)


def assert_racing_slot_rules(row, commit):
    """Refuse commits that would rename the racing slot or put trial documents anywhere else.

    `row` is the locked `GameSlot`; `commit` the validated commit. Raises a 400 `ApiError`."""
    racing = row.character == RACING_SLOT
    character = (commit['slot'].get('character') or '').strip()
    if character and character != row.character and (racing or character == RACING_SLOT):
        raise ApiError(400, {'detail': 'The Drift Circuit slot identity cannot change.'})
    if not racing and any(TRIAL_DOC_KEY.match(doc['key']) for doc in commit['docs']):
        raise ApiError(400, {'detail': 'Trial documents belong in the Drift Circuit slot.'})
