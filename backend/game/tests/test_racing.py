"""Drift Circuit rules on top of the generic save store: the dedicated slot, versioned personal-best
documents, merging, the plausibility floor and the per-circuit leaderboard."""
import threading
import uuid

from django.db import connection

from accounts.tests.base import ApiTestCase, ApiTransactionTestCase
from game.models import GameSlot, GameSlotDoc
from game.racing.floors import MIN_TOTAL_SECONDS


def trial_commit(expect_revision, best_lap=30, best_total=100, revision=2):
    """A racing commit whose total-run metadata identifies which run won."""
    key = f'trial_cyber_grave_circuit_r{revision}'
    return {'expectRevision': expect_revision, 'token': str(uuid.uuid4()),
            'receipt': {'kind': 'trial_record', 'value': {'key': key}},
            'docs': [{'key': key, 'schemaVersion': 1, 'value': {
                'Version': 1, 'Circuit': 'cyber-grave-circuit', 'Revision': revision,
                'BestLap': best_lap, 'BestTotal': best_total, 'DriverId': f'driver-{best_total}',
                'DriverName': f'Driver {best_total}', 'Checkpoints': [best_total / 2, best_total],
                'Poses': [{'Time': best_total}]}}]}


class RacingSlotTests(ApiTestCase):
    def new_slot(self, character='drift_circuit'):
        return self.client.post('/api/game/slots/', {'character': character}, format='json').json()['id']

    def test_dedicated_slot_is_reused_per_account(self):
        a = self.auth(self.make_user('alpha'))
        regular = self.new_slot('Cyber Shogun')
        first, second = self.new_slot(), self.new_slot()
        self.assertEqual(first, second)
        self.assertNotEqual(first, regular)
        self.auth(self.make_user('bravo'))
        self.assertNotEqual(first, self.new_slot())
        self.assertEqual(GameSlot.objects.filter(user=a, character='drift_circuit').count(), 1)

    def test_ownership_and_matching_documents(self):
        self.auth(self.make_user('alpha'))
        racing, regular = self.new_slot(), self.new_slot('Cyber Shogun')
        path = f'/api/game/slots/{racing}/commit/'
        commit = trial_commit(0)
        self.client.credentials()
        self.assertEqual(self.client.post(path, commit, format='json').status_code, 401)
        self.auth(self.make_user('bravo'))
        self.assertEqual(self.client.post(path, commit, format='json').status_code, 404)
        self.auth(self.login_user('alpha'))
        post = lambda p, body: self.client.post(p, body, format='json')  # noqa: E731
        self.assertEqual(post(f'/api/game/slots/{regular}/commit/', commit).status_code, 400)
        self.assertEqual(post(path, {**commit, 'slot': {'character': 'other'}}).status_code, 400)
        for key in ('trial_cyber_grave_circuit', 'trial_cyber_grave_circuit_r1'):
            self.assertEqual(post(path, {**commit, 'docs': [{**commit['docs'][0], 'key': key}]}).status_code, 400)
        saved = post(path, commit)
        self.assertEqual(saved.status_code, 200, saved.content)
        body = saved.json()
        self.assertEqual((body['slot']['character'], body['slot']['total_score']), ('drift_circuit', 0))
        self.assertEqual(body['docs'][commit['docs'][0]['key']]['value'], commit['docs'][0]['value'])

    def login_user(self, username):
        """The existing user row, so `auth` can sign in as it again."""
        from accounts.models import User
        return User.objects.get(username=username)

    def test_merge_keeps_each_best_independently(self):
        self.auth(self.make_user('alpha'))
        path = f'/api/game/slots/{self.new_slot()}/commit/'
        post = lambda body: self.client.post(path, body, format='json')  # noqa: E731
        first, lap = trial_commit(0), trial_commit(0, 25, 110)
        key = first['docs'][0]['key']
        self.assertEqual(post(first).json()['slot']['revision'], 1)
        conflict = post(lap)
        self.assertEqual((conflict.status_code, conflict.json()['error']), (409, 'revision_conflict'))
        lap['expectRevision'] = conflict.json()['slot']['revision']
        merged = post(lap).json()
        self.assertEqual(merged['docs'][key]['value'], {**first['docs'][0]['value'], 'BestLap': 25})
        self.assertEqual(post(lap).json()['status'], 'alreadyCommitted')

        total = trial_commit(merged['slot']['revision'], 27, 90)
        del total['docs'][0]['value']['Poses']
        faster = post(total).json()
        slower = post(trial_commit(faster['slot']['revision'], 31, 115)).json()
        self.assertEqual(slower['docs'][key]['value'], {**total['docs'][0]['value'], 'BestLap': 25})
        earlier = trial_commit(slower['slot']['revision'], 20, 80, 1)
        isolated = post(earlier)
        self.assertEqual(isolated.status_code, 200)
        self.assertEqual(isolated.json()['docs'][key]['value'], slower['docs'][key]['value'])
        self.assertEqual(isolated.json()['docs'][earlier['docs'][0]['key']]['value'], earlier['docs'][0]['value'])


class RacingBoardTests(ApiTestCase):
    def upload(self, slot_id, circuit, total, revision):
        key = f"trial_{circuit.replace('-', '_')}_r2"
        value = {'Version': 1, 'Circuit': circuit, 'Revision': 2, 'BestLap': 30, 'BestTotal': total}
        response = self.client.post(f'/api/game/slots/{slot_id}/commit/', {
            'expectRevision': revision, 'docs': [{'key': key, 'value': value}]}, format='json')
        self.assertEqual(response.status_code, 200, response.content)

    def test_ranks_each_track_by_fastest_total(self):
        for name, totals in (('alpha', [101.5, 99]), ('bravo', [100.25])):
            self.auth(self.make_user(name))
            slot = self.client.post('/api/game/slots/', {'character': 'drift_circuit'}, format='json').json()['id']
            for i, total in enumerate(totals):
                self.upload(slot, 'stratos-docks', total, i)
            if name == 'alpha':
                self.upload(slot, 'little-tokyo-skyport', 200, len(totals))
        self.client.credentials()
        get = lambda query: self.client.get(f'/api/game/leaderboard/{query}')  # noqa: E731
        self.assertEqual(get('?trial=trial_stratos_docks_r2').json(), [
            {'rank': 1, 'username': 'alpha', 'time': 99}, {'rank': 2, 'username': 'bravo', 'time': 100.25}])
        self.assertEqual(get('?trial=trial_little_tokyo_skyport_r2').json(), [{'rank': 1, 'username': 'alpha', 'time': 200}])
        self.assertEqual(get('?trial=trial_stratos_docks_r1').json(), [], 'an old layout has its own board')
        for query in ('?trial=world', '?trial=trial_x_r1&trial=trial_y_r1'):
            self.assertEqual(get(query).status_code, 400, query)

    def test_refuses_and_hides_impossibly_quick_totals(self):
        user = self.auth(self.make_user('alpha'))
        slot = self.client.post('/api/game/slots/', {'character': 'drift_circuit'}, format='json').json()['id']
        key = 'trial_stratos_docks_r2'
        value = lambda total: {'Version': 1, 'Circuit': 'stratos-docks', 'Revision': 2, 'BestLap': 1, 'BestTotal': total}  # noqa: E731
        refused = self.client.post(f'/api/game/slots/{slot}/commit/', {
            'expectRevision': 0, 'docs': [{'key': key, 'value': value(MIN_TOTAL_SECONDS[key] - 0.5)}]}, format='json')
        self.assertEqual(refused.status_code, 400)
        # A time stored before the floor existed stays in the account but is not ranked.
        GameSlotDoc.objects.create(slot_id=slot, doc_key=key, value=value(5))
        board = lambda: self.client.get(f'/api/game/leaderboard/?trial={key}').json()  # noqa: E731
        self.assertEqual(board(), [])
        GameSlotDoc.objects.filter(slot_id=slot).update(value=value(MIN_TOTAL_SECONDS[key]))
        self.assertEqual(board(), [{'rank': 1, 'username': user.username, 'time': MIN_TOTAL_SECONDS[key]}])

    def test_trial_index_exists(self):
        with connection.cursor() as cursor:
            cursor.execute("SELECT 1 FROM pg_indexes WHERE indexname = 'game_slot_doc_key_idx'")
            self.assertIsNotNone(cursor.fetchone())


class RacingConcurrencyTests(ApiTransactionTestCase):
    def test_concurrent_creates_make_one_slot(self):
        """Two simultaneous first uploads must share one Drift Circuit slot."""
        user = self.make_user('alpha')
        from game import saves
        ids, errors = [], []

        def create():
            try:
                ids.append(saves.create_slot(user.id, 'drift_circuit')['id'])
            except Exception as error:  # pragma: no cover - reported below
                errors.append(error)
            finally:
                connection.close()

        threads = [threading.Thread(target=create) for _ in range(2)]
        [t.start() for t in threads]
        [t.join() for t in threads]
        self.assertEqual(errors, [])
        self.assertEqual(len(set(ids)), 1)
        self.assertEqual(GameSlot.objects.filter(user=user, character='drift_circuit').count(), 1)
