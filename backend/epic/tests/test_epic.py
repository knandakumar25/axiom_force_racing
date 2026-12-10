"""Epic sign-in, account linking and Epic account deletion.

Tokens are signed with a key pair made for the test run, so nothing contacts Epic.
"""
import time
from unittest import mock

import jwt
from cryptography.hazmat.primitives.asymmetric import rsa
from django.test import override_settings

from accounts.account_deletion import delete_account
from accounts.models import User
from accounts.tests.base import ApiTestCase
from epic.models import EpicIdentity

KEY = rsa.generate_private_key(public_exponent=65537, key_size=2048)
OTHER_KEY = rsa.generate_private_key(public_exponent=65537, key_size=2048)
CLIENT_ID = 'test-client-id'
ACCOUNT = '0123456789abcdef0123456789abcdef'


def id_token(subject=ACCOUNT, key=KEY, algorithm='RS256', **overrides):
    """An Epic-shaped ID token; `overrides` replace claims, and a claim set to None is left out."""
    now = int(time.time())
    claims = {'iss': 'https://api.epicgames.dev/epic/oauth/v2', 'sub': subject, 'aud': CLIENT_ID,
              'iat': now, 'exp': now + 600, **overrides}
    claims = {name: value for name, value in claims.items() if value is not None}
    return jwt.encode(claims, key if algorithm != 'none' else None, algorithm=algorithm)


@override_settings(EPIC_CLIENT_ID=CLIENT_ID)
class EpicTestCase(ApiTestCase):
    """Replaces Epic's published signing key with the test key."""

    def setUp(self):
        super().setUp()
        patcher = mock.patch('epic.verify._trusted_key', return_value=KEY.public_key())
        patcher.start()
        self.addCleanup(patcher.stop)

    def post(self, path, **body):
        """POST JSON to an Epic route."""
        return self.client.post(f'/api/auth/epic/{path}', body, format='json')


class SignInTests(EpicTestCase):
    """POST /api/auth/epic/."""

    def test_first_sign_in_creates_an_account_and_later_ones_reuse_it(self):
        first = self.post('', id_token=id_token())
        self.assertEqual(first.status_code, 200, first.content)
        second = self.post('', id_token=id_token())
        self.assertEqual(second.json()['user']['id'], first.json()['user']['id'])
        self.assertEqual(User.objects.count(), 1)
        user = User.objects.get()
        self.assertTrue(user.username.startswith('Driver-'))
        self.assertTrue(user.email.endswith('@epic.invalid'))
        self.assertFalse(user.has_usable_password())
        self.assertFalse(first.json()['linked'])
        self.assertIn('no-store', first['Cache-Control'])

    def test_the_access_token_works_on_the_api(self):
        access = self.post('', id_token=id_token()).json()['access']
        self.client.credentials(HTTP_AUTHORIZATION=f'Bearer {access}')
        self.assertEqual(self.client.get('/api/auth/profile/').status_code, 200)

    def test_bad_tokens_are_refused_and_create_nothing(self):
        bad = {
            'wrong audience': id_token(aud='someone-else'),
            'wrong issuer': id_token(iss='https://example.com/epic/oauth/v2'),
            'look-alike issuer': id_token(iss='https://api.epicgames.dev.example.com/epic/oauth/v2'),
            'expired': id_token(exp=int(time.time()) - 60),
            'no expiry': id_token(exp=None),
            'wrong key': id_token(key=OTHER_KEY),
            'unsigned': id_token(algorithm='none'),
            'odd subject': id_token(subject='../admin'),
            'not a token': 'hello',
            'missing': None,
        }
        for label, token in bad.items():
            with self.subTest(label):
                self.assertEqual(self.post('', id_token=token).status_code, 403)
        self.assertEqual(User.objects.count(), 0)

    @override_settings(EPIC_CLIENT_ID='')
    def test_refused_when_not_configured(self):
        self.assertEqual(self.post('', id_token=id_token()).status_code, 403)

    def test_an_inactive_account_cannot_sign_in(self):
        self.post('', id_token=id_token())
        User.objects.update(is_active=False)
        self.assertEqual(self.post('', id_token=id_token()).status_code, 403)

    def test_get_is_not_allowed(self):
        self.assertEqual(self.client.get('/api/auth/epic/').status_code, 405)


class LinkTests(EpicTestCase):
    """POST /api/auth/epic/link/ with the existing account's Bearer token."""

    def test_linking_moves_the_identity_and_removes_the_auto_account(self):
        auto = self.post('', id_token=id_token()).json()['user']['id']
        ada = self.auth()
        response = self.post('link/', id_token=id_token())
        self.assertEqual(response.status_code, 200, response.content)
        self.assertEqual(response.json()['user']['id'], ada.id)
        self.assertTrue(response.json()['linked'])
        self.assertFalse(User.objects.filter(pk=auto).exists())
        self.assertEqual(EpicIdentity.objects.get().user_id, ada.id)
        self.client.credentials()
        self.assertEqual(self.post('', id_token=id_token()).json()['user']['id'], ada.id)

    def test_linking_twice_is_harmless(self):
        self.auth()
        self.assertEqual(self.post('link/', id_token=id_token()).status_code, 200)
        self.assertEqual(self.post('link/', id_token=id_token()).status_code, 200)
        self.assertEqual(EpicIdentity.objects.count(), 1)

    def test_linking_needs_a_signed_in_account(self):
        self.assertEqual(self.post('link/', id_token=id_token()).status_code, 403)

    def test_an_epic_account_linked_elsewhere_stays_there(self):
        ada = self.auth()
        self.post('link/', id_token=id_token())
        self.auth(self.make_user('bob'))
        response = self.post('link/', id_token=id_token())
        self.assertEqual((response.status_code, response.json()['error']), (409, 'epic_already_linked'))
        self.assertEqual(EpicIdentity.objects.get().user_id, ada.id)

    def test_an_account_holds_one_epic_identity(self):
        self.auth()
        self.post('link/', id_token=id_token())
        response = self.post('link/', id_token=id_token(subject='f' * 32))
        self.assertEqual((response.status_code, response.json()['error']), (409, 'account_already_linked'))


class DeleteTests(EpicTestCase):
    """POST /api/auth/epic/delete/, for accounts that Epic sign-in created."""

    def test_deletes_the_account_and_its_identity(self):
        self.post('', id_token=id_token())
        response = self.post('delete/', id_token=id_token(), confirmation='DELETE')
        self.assertEqual(response.status_code, 200, response.content)
        self.assertEqual((User.objects.count(), EpicIdentity.objects.count()), (0, 0))

    def test_needs_the_confirmation_word(self):
        self.post('', id_token=id_token())
        self.assertEqual(self.post('delete/', id_token=id_token()).status_code, 400)
        self.assertEqual(User.objects.count(), 1)

    def test_a_linked_account_is_not_deleted_by_epic_alone(self):
        self.auth()
        self.post('link/', id_token=id_token())
        response = self.post('delete/', id_token=id_token(), confirmation='DELETE')
        self.assertEqual((response.status_code, response.json()['error']), (409, 'linked_account'))
        self.assertEqual(User.objects.count(), 1)

    def test_nothing_to_delete(self):
        self.assertEqual(self.post('delete/', id_token=id_token(), confirmation='DELETE').status_code, 404)

    def test_the_normal_account_deletion_removes_the_identity(self):
        ada = self.auth()
        self.post('link/', id_token=id_token())
        delete_account(ada.id)
        self.assertEqual(EpicIdentity.objects.count(), 0)
