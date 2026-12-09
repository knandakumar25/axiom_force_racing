"""Game saves: ownership, all-or-nothing commits, receipts, revisions, limits and deletion."""
import uuid
from unittest import mock

from django.test import override_settings

from accounts.models import ClerkDeletion, User
from accounts.tests.base import ApiTestCase
from game.models import GameAccountDoc, GameSlot, GameSlotDoc, GameSlotReceipt


class SlotTests(ApiTestCase):
    def setUp(self):
        super().setUp()
        self.user = self.auth()

    def new_slot(self, character='Cyber Shogun'):
        return self.client.post('/api/game/slots/', {'character': character}, format='json').json()

    def commit(self, slot_id, **body):
        return self.client.post(f'/api/game/slots/{slot_id}/commit/', body, format='json')

    def test_requires_sign_in(self):
        self.client.credentials()
        for path in ('/api/game/slots/', '/api/game/account-docs/'):
            self.assertEqual(self.client.get(path).status_code, 401)
        self.assertEqual(self.client.get('/api/game/leaderboard/').status_code, 200)

    def test_create_list_get_delete(self):
        slot = self.new_slot()
        self.assertEqual((slot['character'], slot['current_level'], slot['revision']), ('Cyber Shogun', 1, 0))
        self.assertEqual(len(self.client.get('/api/game/slots/').json()), 1)
        self.assertEqual(self.client.get(f'/api/game/slots/{slot["id"]}/').json()['docs'], {})
        self.assertEqual(self.client.delete(f'/api/game/slots/{slot["id"]}/').json(), {'deleted': 1})
        self.assertEqual(self.client.delete(f'/api/game/slots/{slot["id"]}/').status_code, 404)
        bad = self.client.post('/api/game/slots/', {}, format='json')
        self.assertEqual(bad.status_code, 400)

    def test_other_users_slots_are_invisible(self):
        slot = self.new_slot()
        other = self.make_user('bob')
        self.auth(other)
        self.assertEqual(self.client.get('/api/game/slots/').json(), [])
        self.assertEqual(self.client.get(f'/api/game/slots/{slot["id"]}/').status_code, 404)
        self.assertEqual(self.commit(slot['id'], expectRevision=0).status_code, 404)
        self.assertEqual(self.client.delete(f'/api/game/slots/{slot["id"]}/').status_code, 404)
        self.assertEqual(self.client.get('/api/game/slots/abc/').status_code, 404)

    def test_commit_applies_everything_and_bumps_revision(self):
        slot = self.new_slot()
        response = self.commit(slot['id'], expectRevision=0, slot={'scoreAdd': 500, 'collectablesAdd': 3, 'levelAtLeast': 4},
                               docs=[{'key': 'world', 'schemaVersion': 2, 'value': {'x': 1}}, {'key': 'progression', 'value': {'y': 2}}])
        body = response.json()
        self.assertEqual((response.status_code, body['status']), (200, 'committed'))
        self.assertEqual((body['slot']['total_score'], body['slot']['collectables'], body['slot']['current_level'],
                          body['slot']['revision']), (500, 3, 4, 1))
        self.assertEqual(body['docs']['world'], {'schemaVersion': 2, 'value': {'x': 1}})
        later = self.commit(slot['id'], expectRevision=1, slot={'levelAtLeast': 2, 'scoreAdd': 5}).json()
        self.assertEqual((later['slot']['current_level'], later['slot']['total_score']), (4, 505))  # never lowered

    def test_stale_revision_is_refused_with_snapshot(self):
        slot = self.new_slot()
        self.commit(slot['id'], expectRevision=0, slot={'scoreAdd': 1})
        response = self.commit(slot['id'], expectRevision=0, slot={'scoreAdd': 1})
        body = response.json()
        self.assertEqual((response.status_code, body['error']), (409, 'revision_conflict'))
        self.assertEqual(body['slot']['revision'], 1)

    def test_receipts_make_retries_safe(self):
        slot = self.new_slot()
        token = str(uuid.uuid4())
        first = self.commit(slot['id'], expectRevision=0, token=token, receipt={'kind': 'pickup', 'value': {'id': 7}},
                            slot={'scoreAdd': 10})
        self.assertEqual(first.json()['status'], 'committed')
        retry = self.commit(slot['id'], expectRevision=0, token=token, receipt={'kind': 'pickup', 'value': {'id': 7}},
                            slot={'scoreAdd': 10})
        self.assertEqual((retry.status_code, retry.json()['status'], retry.json()['slot']['total_score']), (200, 'alreadyCommitted', 10))
        different = self.commit(slot['id'], expectRevision=1, token=token, receipt={'kind': 'pickup', 'value': {'id': 8}})
        self.assertEqual((different.status_code, different.json()['error']), (409, 'receipt_mismatch'))
        self.assertEqual(GameSlotReceipt.objects.count(), 1)

    def test_older_schema_never_overwrites_newer(self):
        slot = self.new_slot()
        self.commit(slot['id'], expectRevision=0, docs=[{'key': 'world', 'schemaVersion': 3, 'value': {'a': 1}}])
        response = self.commit(slot['id'], expectRevision=1, slot={'scoreAdd': 99},
                               docs=[{'key': 'world', 'schemaVersion': 2, 'value': {'a': 0}}])
        self.assertEqual((response.status_code, response.json()['error']), (409, 'schema_newer'))
        self.assertEqual(GameSlot.objects.get(pk=slot['id']).total_score, 0)  # nothing applied
        self.assertEqual(GameSlotDoc.objects.get(slot_id=slot['id'], doc_key='world').value, {'a': 1})

    def test_commit_validation(self):
        slot = self.new_slot()
        cases = [
            {},
            {'expectRevision': -1},
            {'expectRevision': 0, 'token': 'nope'},
            {'expectRevision': 0, 'token': str(uuid.uuid4())},
            {'expectRevision': 0, 'slot': {'levelAtLeast': 100}},
            {'expectRevision': 0, 'slot': {'scoreAdd': -1}},
            {'expectRevision': 0, 'docs': [{'key': 'evil', 'value': {}}]},
            {'expectRevision': 0, 'docs': [{'key': 'world', 'value': {}}, {'key': 'world', 'value': {}}]},
            {'expectRevision': 0, 'docs': [{'key': 'world', 'value': 'text'}]},
            {'expectRevision': 0, 'docs': [{'key': 'world:la_1-x', 'schemaVersion': 0, 'value': {}}]},
        ]
        for body in cases:
            self.assertEqual(self.commit(slot['id'], **body).status_code, 400, body)
        ok = self.commit(slot['id'], expectRevision=0, docs=[{'key': 'world:tokyo', 'value': {'a': 1}}])
        self.assertEqual(ok.status_code, 200)

    def test_size_limits(self):
        slot = self.new_slot()
        big = {'k': 'x' * (256 * 1024)}
        self.assertEqual(self.commit(slot['id'], expectRevision=0, docs=[{'key': 'world', 'value': big}]).status_code, 413)
        many = [{'key': f'world:c{i}', 'value': {'k': 'x' * 200_000}} for i in range(6)]
        self.assertEqual(self.commit(slot['id'], expectRevision=0, docs=many).status_code, 413)
        self.assertEqual(self.commit(slot['id'], expectRevision=0, docs=[{'key': 'world', 'value': {}}] * 21).status_code, 400)

    def test_account_docs(self):
        self.assertEqual(self.client.put('/api/game/account-docs/user_settings/', {'volume': 3}, format='json').json(),
                         {'saved': 'user_settings'})
        self.client.put('/api/game/account-docs/user_settings/', {'volume': 5}, format='json')
        self.assertEqual(self.client.get('/api/game/account-docs/').json(), {'user_settings': {'volume': 5}})
        self.assertEqual(self.client.put('/api/game/account-docs/other/', {}, format='json').status_code, 404)
        self.assertEqual(self.client.put('/api/game/account-docs/user_settings/', [1], format='json').status_code, 400)

    def test_leaderboard_is_public_and_minimal(self):
        slot = self.new_slot()
        self.commit(slot['id'], expectRevision=0, slot={'scoreAdd': 900, 'levelAtLeast': 3})
        bob = self.make_user('bob')
        self.auth(bob)
        other = self.new_slot()
        self.commit(other['id'], expectRevision=0, slot={'scoreAdd': 100})
        self.client.credentials()
        board = self.client.get('/api/game/leaderboard/').json()
        self.assertEqual(board, [{'rank': 1, 'username': 'ada', 'score': 900, 'level': 3},
                                 {'rank': 2, 'username': 'bob', 'score': 100, 'level': 1}])
        User.objects.filter(username='ada').update(is_active=False)
        self.assertEqual([r['username'] for r in self.client.get('/api/game/leaderboard/').json()], ['bob'])

    def test_write_throttle_is_per_user(self):
        with override_settings(GAME_WRITES_PER_USER_PER_MINUTE=2):
            codes = [self.client.post('/api/game/slots/', {'character': 'A'}, format='json').status_code for _ in range(3)]
            self.assertEqual(codes, [201, 201, 429])
            self.assertEqual(self.client.get('/api/game/slots/').status_code, 200)  # reads are free


class DeletionTests(ApiTestCase):
    def test_delete_account_removes_saves_and_queues_clerk(self):
        user = User.objects.create_user('cl', 'cl@example.com', None, clerk_user_id='user_abc123')
        slot = GameSlot.objects.create(user=user, character='X')
        GameSlotDoc.objects.create(slot=slot, doc_key='world', value={})
        GameSlotReceipt.objects.create(slot=slot, token=uuid.uuid4(), kind='k', value={})
        GameAccountDoc.objects.create(user=user, doc_key='user_settings', value={})
        from accounts import account_deletion
        result = account_deletion.delete_account(user.id)
        self.assertEqual(result, {'deleted': True, 'email': 'cl@example.com', 'clerk_user_id': 'user_abc123'})
        for model in (GameSlot, GameSlotDoc, GameSlotReceipt, GameAccountDoc):
            self.assertEqual(model.objects.count(), 0)
        self.assertTrue(ClerkDeletion.objects.filter(clerk_user_id='user_abc123').exists())
        self.assertFalse(account_deletion.delete_account(user.id)['deleted'])

    def test_clerk_retry_schedule_and_success(self):
        from accounts import account_deletion, clerk
        ClerkDeletion.objects.create(clerk_user_id='user_abc123')
        with mock.patch('accounts.clerk.delete_clerk_user', side_effect=clerk.ClerkUnavailable('down')):
            self.assertEqual(account_deletion.process_clerk_deletions(), {'deleted': 0, 'failed': 1, 'stuck': 0})
        row = ClerkDeletion.objects.get()
        self.assertEqual((row.attempts, row.last_error), (1, 'down'))
        self.assertEqual(account_deletion.process_clerk_deletions()['failed'], 0)  # not due for an hour
        ClerkDeletion.objects.update(next_attempt_at=row.queued_at)
        with mock.patch('accounts.clerk.delete_clerk_user', return_value='deleted'):
            self.assertEqual(account_deletion.process_clerk_deletions()['deleted'], 1)
        self.assertEqual(ClerkDeletion.objects.count(), 0)

    def test_purge_expired(self):
        from datetime import timedelta
        from django.utils import timezone
        from accounts import tokens
        from accounts.models import BrowserSession, RefreshToken, TwoFactorCode
        user = self.make_user()
        old = timezone.now() - timedelta(days=2)
        RefreshToken.objects.create(jti=uuid.uuid4(), user=user, family=uuid.uuid4(), expires_at=old)
        RefreshToken.objects.create(jti=uuid.uuid4(), user=user, family=uuid.uuid4(), expires_at=timezone.now() + timedelta(days=1))
        TwoFactorCode.objects.create(user=user, code='123456', purpose='login', created_at=old)
        BrowserSession.objects.create(session_id=uuid.uuid4(), expires_at=old)
        self.assertEqual(tokens.purge_expired(), {'refresh_tokens': 1, 'codes': 1, 'browser_sessions': 1})
        self.assertEqual(RefreshToken.objects.count(), 1)
