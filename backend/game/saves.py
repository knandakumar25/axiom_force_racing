"""Per-account game saves (2026-11-18). The game calculates rewards and world state; this module
stores them per account with the guarantees the game used to get from direct SQL transactions:

- Ownership: every query is scoped to the signed-in user; another user's slot looks absent.
- All-or-nothing commits: `commit_slot` applies slot changes, documents and a receipt in one
  transaction, holding the slot row lock so commits to one slot run one at a time.
- Retry safety: a commit may carry a `token`. The first commit stores a receipt under it; a retry
  with the same token and the same receipt value returns `alreadyCommitted` without applying
  anything again, and the same token with a different value is refused.
- Conflict detection: each slot has a `revision`. A commit names the revision it read
  (`expectRevision`); if another commit landed first it is refused with the current snapshot so the
  game can reload, recompute and retry.
- No downgrades: a document stored with a newer `schemaVersion` is never overwritten by an older one.
"""
import json
import re
import uuid

from django.db import transaction
from django.db.models import F, Max, Q
from django.db.models.functions import Greatest
from django.utils import timezone

from accounts.errors import ApiError

from .models import GameAccountDoc, GameSlot, GameSlotDoc, GameSlotReceipt
from .racing.trials import (RACING_SLOT, TRIAL_DOC_KEY, assert_racing_slot_rules, find_or_create_racing_slot,
                            merge_trial_record, validate_trial_record)

#: Per-slot document keys: the Los Angeles world, other cities' worlds, and slot progression.
SLOT_DOC_KEY = re.compile(r'^(world|world:[a-z0-9_-]{1,40}|progression)\Z')
#: Account-wide document keys (settings and operative progression).
ACCOUNT_DOC_KEYS = ('user_settings', 'user_keybindings', 'input_prompt_settings', 'operative_progression')
MAX_DOC_BYTES = 256 * 1024
MAX_COMMIT_BYTES = 1024 * 1024
MAX_COMMIT_DOCS = 20


def bad(detail):
    """A 400 with a `detail` message."""
    return ApiError(400, {'detail': detail})


def is_int(value, low, high):
    """True for a whole number (not a bool) between `low` and `high`."""
    return isinstance(value, int) and not isinstance(value, bool) and low <= value <= high


def json_bytes(value):
    """Byte length of a value written as compact JSON."""
    return len(json.dumps(value, separators=(',', ':'), ensure_ascii=False).encode('utf-8'))


def slot_of(row):
    """The public shape of a slot."""
    return {'id': row.id, 'character': row.character, 'current_level': row.current_level,
            'total_score': row.total_score, 'collectables': row.collectables,
            'created_at': row.created_at, 'last_played': row.last_played, 'revision': row.revision}


def snapshot(row):
    """A slot with all its documents: `{slot, docs: {key: {schemaVersion, value}}}`."""
    docs = GameSlotDoc.objects.filter(slot_id=row.id).order_by('doc_key')
    return {'slot': slot_of(row),
            'docs': {d.doc_key: {'schemaVersion': d.schema_version, 'value': d.value} for d in docs}}


def slot_id_of(value):
    """Parse a slot id from the URL; anything else is a 404 (never reveals other users' ids)."""
    try:
        parsed = int(value)
    except (TypeError, ValueError):
        parsed = 0
    if parsed <= 0 or parsed > 2 ** 63 - 1 or not (str(value).isascii() and str(value).isdigit()):
        raise ApiError(404, {'detail': 'Save not found.'})
    return parsed


def list_slots(user_id):
    """The player's slots, most recently played first."""
    return [slot_of(r) for r in GameSlot.objects.filter(user_id=user_id).order_by('-last_played', '-id')]


def create_slot(user_id, character):
    """Create a slot for the player. The Drift Circuit slot (`drift_circuit`) is get-or-create: a
    player has one, so asking again returns the existing slot."""
    if not isinstance(character, str) or not character.strip() or len(character) > 100:
        raise bad('character is required (at most 100 characters).')
    if character.strip() == RACING_SLOT:
        return slot_of(find_or_create_racing_slot(user_id))
    return slot_of(GameSlot.objects.create(user_id=user_id, character=character.strip()))


def get_slot(user_id, slot_id):
    """One slot with its documents, or a 404 when it is missing or belongs to someone else."""
    row = GameSlot.objects.filter(pk=slot_id_of(slot_id), user_id=user_id).first()
    if row is None:
        raise ApiError(404, {'detail': 'Save not found.'})
    return snapshot(row)


def delete_slots(user_id, slot_id=None):
    """Delete one of the player's slots (documents and receipts go with it), or all of them when
    `slot_id` is None. Returns how many slots were deleted."""
    rows = GameSlot.objects.filter(user_id=user_id)
    if slot_id is not None:
        rows = rows.filter(pk=slot_id_of(slot_id))
    with transaction.atomic():
        ids = list(rows.values_list('id', flat=True))
        GameSlotReceipt.objects.filter(slot_id__in=ids).delete()
        GameSlotDoc.objects.filter(slot_id__in=ids).delete()
        GameSlot.objects.filter(pk__in=ids).delete()
    if slot_id is not None and not ids:
        raise ApiError(404, {'detail': 'Save not found.'})
    return len(ids)


def validate_commit(body):
    """Check a commit body and return it normalised. Raises 400 or 413 on anything malformed."""
    if not isinstance(body, dict):
        raise bad('A JSON body is required.')
    expect = body.get('expectRevision')
    token, receipt = body.get('token'), body.get('receipt')
    slot, docs = body.get('slot', {}), body.get('docs', [])
    if not is_int(expect, 0, 2 ** 53):
        raise bad('expectRevision must be the revision you read.')
    if token is not None:
        try:
            if not isinstance(token, str):
                raise ValueError
            uuid.UUID(token)
        except ValueError:
            raise bad('token must be a UUID.') from None
        if (not isinstance(receipt, dict) or not isinstance(receipt.get('kind'), str)
                or not re.fullmatch(r'[a-z_]{1,40}', receipt['kind']) or 'value' not in receipt):
            raise bad('A token needs a receipt {kind, value}.')
        if json_bytes(receipt['value']) > 16 * 1024:
            raise ApiError(413, {'detail': 'Receipt is too large.'})
    if not isinstance(slot, dict):
        raise bad('slot must be an object.')
    character = slot.get('character')
    if 'character' in slot and (not isinstance(character, str) or not character.strip() or len(character) > 100):
        raise bad('slot.character is invalid.')
    if 'levelAtLeast' in slot and not is_int(slot['levelAtLeast'], 1, 99):
        raise bad('slot.levelAtLeast must be 1-99.')
    if 'scoreAdd' in slot and not is_int(slot['scoreAdd'], 0, 1_000_000_000):
        raise bad('slot.scoreAdd must be 0 or more.')
    if 'collectablesAdd' in slot and not is_int(slot['collectablesAdd'], 0, 1_000_000):
        raise bad('slot.collectablesAdd must be 0 or more.')
    if not isinstance(docs, list) or len(docs) > MAX_COMMIT_DOCS:
        raise bad(f'docs must be a list of at most {MAX_COMMIT_DOCS}.')
    total, seen, clean = 0, set(), []
    for doc in docs:
        if (not isinstance(doc, dict) or not isinstance(doc.get('key'), str)
                or not (SLOT_DOC_KEY.match(doc['key']) or TRIAL_DOC_KEY.match(doc['key']))):
            raise bad('A document key is not allowed.')
        if doc['key'] in seen:
            raise bad('A document key appears twice.')
        seen.add(doc['key'])
        version = doc.get('schemaVersion', 1)
        if not is_int(version, 1, 1000):
            raise bad('schemaVersion must be 1 or more.')
        if not isinstance(doc.get('value'), (dict, list)):
            raise bad('A document value must be a JSON object.')
        size = json_bytes(doc['value'])
        if size > MAX_DOC_BYTES:
            raise ApiError(413, {'detail': f'Document {doc["key"]} is too large.'})
        total += size
        entry = {'key': doc['key'], 'schemaVersion': version, 'value': doc['value']}
        if TRIAL_DOC_KEY.match(doc['key']):
            validate_trial_record(entry)
        clean.append(entry)
    if total > MAX_COMMIT_BYTES:
        raise ApiError(413, {'detail': 'Commit is too large.'})
    return {'expectRevision': expect, 'token': token, 'receipt': receipt, 'slot': slot, 'docs': clean}


def commit_slot(user_id, slot_id, commit):
    """Apply one all-or-nothing commit to a slot (see the module docstring for the rules).

    Returns `{status: 'committed' | 'alreadyCommitted', slot, docs}`. Raises 404 for a missing slot
    and 409 (`receipt_mismatch`, `revision_conflict`, `schema_newer`); the revision conflict
    carries the current snapshot."""
    with transaction.atomic():
        row = GameSlot.objects.select_for_update().filter(pk=slot_id_of(slot_id), user_id=user_id).first()
        if row is None:
            raise ApiError(404, {'detail': 'Save not found.'})
        assert_racing_slot_rules(row, commit)
        # Receipts are checked before the revision: a retry after a lost answer must succeed even
        # though its own first attempt already moved the revision on.
        if commit['token']:
            existing = GameSlotReceipt.objects.filter(slot_id=row.id, token=commit['token']).first()
            if existing is not None:
                if existing.kind != commit['receipt']['kind'] or existing.value != commit['receipt']['value']:
                    raise ApiError(409, {'error': 'receipt_mismatch',
                                         'detail': 'This token was already used for a different result.'})
                return {'status': 'alreadyCommitted', **snapshot(row)}
        if row.revision != commit['expectRevision']:
            raise ApiError(409, {'error': 'revision_conflict', 'detail': 'The save changed since you read it.',
                                 **snapshot(row)})
        for doc in commit['docs']:
            current = GameSlotDoc.objects.filter(slot_id=row.id, doc_key=doc['key']).first()
            if current is not None and current.schema_version > doc['schemaVersion']:
                raise ApiError(409, {'error': 'schema_newer',
                                     'detail': f'Document {doc["key"]} was saved by a newer game version.'})
            value = doc['value']
            if TRIAL_DOC_KEY.match(doc['key']):  # personal bests merge instead of overwrite
                value = merge_trial_record(current.value if current else None, value)
            GameSlotDoc.objects.update_or_create(slot_id=row.id, doc_key=doc['key'], defaults={
                'schema_version': doc['schemaVersion'], 'value': value})
        slot = commit['slot']
        updates = {'last_played': timezone.now(), 'revision': F('revision') + 1}
        if slot.get('character') is not None:
            updates['character'] = slot['character'].strip()
        if slot.get('levelAtLeast') is not None:
            updates['current_level'] = Greatest(F('current_level'), slot['levelAtLeast'])
        if slot.get('scoreAdd') is not None:
            updates['total_score'] = F('total_score') + slot['scoreAdd']
        if slot.get('collectablesAdd') is not None:
            updates['collectables'] = F('collectables') + slot['collectablesAdd']
        GameSlot.objects.filter(pk=row.id).update(**updates)
        if commit['token']:
            GameSlotReceipt.objects.create(slot_id=row.id, token=commit['token'],
                                           kind=commit['receipt']['kind'], value=commit['receipt']['value'])
        return {'status': 'committed', **snapshot(GameSlot.objects.get(pk=row.id))}


def get_account_docs(user_id):
    """All of the player's account documents as `{key: value}`."""
    return {d.doc_key: d.value for d in GameAccountDoc.objects.filter(user_id=user_id)}


def put_account_doc(user_id, key, value):
    """Replace one account document. Only the whitelisted keys are accepted."""
    if key not in ACCOUNT_DOC_KEYS:
        raise ApiError(404, {'detail': 'Unknown setting.'})
    if not isinstance(value, dict):
        raise bad('The value must be a JSON object.')
    if json_bytes(value) > MAX_DOC_BYTES:
        raise ApiError(413, {'detail': 'Value is too large.'})
    GameAccountDoc.objects.update_or_create(user_id=user_id, doc_key=key, defaults={
        'value': value, 'updated_at': timezone.now()})


def leaderboard(limit=50):
    """The public leaderboard: each active account's best slot score, highest first. Only
    usernames and scores are returned, never ids or emails."""
    rows = (GameSlot.objects.filter(user__is_active=True, total_score__gt=0)
            .values('user_id', 'user__username')
            .annotate(best=Max('total_score'), level=Max('current_level'))
            .order_by('-best', 'user__username')[:limit])
    return [{'rank': i + 1, 'username': r['user__username'], 'score': r['best'], 'level': r['level']}
            for i, r in enumerate(rows)]
