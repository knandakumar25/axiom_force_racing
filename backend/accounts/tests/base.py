"""Shared test helpers: a fast-hashing test case, user factories and a Clerk stub."""
from unittest import mock

from django.core import mail
from django.test import TestCase, TransactionTestCase, override_settings
from rest_framework.test import APIClient

from accounts import users
from accounts.throttles import reset_throttles

FAST = dict(PASSWORD_ITERATIONS=1000, TRUSTED_PROXY_ADDRESSES=['127.0.0.1'], CLERK_SECRET_KEY='sk_test',
            CLERK_ISSUER='https://clerk.test', CLERK_AUTHORIZED_PARTIES=['http://localhost:5173'])


class ApiMixin:
    """Gives each test an API client, an empty outbox and fresh rate-limit counters."""

    def setUp(self):
        super().setUp()
        reset_throttles()
        self.client = APIClient()
        mail.outbox = []
        self.addCleanup(reset_throttles)

    def make_user(self, username='ada', password='correct horse 9', email=None, **fields):
        """Create an account the way registration does; returns the user."""
        return users.create_user({'username': username, 'email': email or f'{username}@example.com',
                                  'country': 'Japan', **fields}, password)

    def login(self, username='ada', password='correct horse 9'):
        """Sign in over the API; returns the JSON body."""
        response = self.client.post('/api/auth/login/', {'username': username, 'password': password}, format='json')
        self.assertEqual(response.status_code, 200, response.content)
        return response.json()

    def auth(self, user=None):
        """Sign the client in as `user` (created when omitted) and return the user."""
        user = user or self.make_user()
        body = self.login(user.username)
        self.client.credentials(HTTP_AUTHORIZATION=f'Bearer {body["access"]}')
        return user

    def last_code(self):
        """The 6-digit code in the newest mail."""
        import re
        return re.search(r'\b(\d{6})\b', mail.outbox[-1].body).group(1)


@override_settings(**FAST)
class ApiTestCase(ApiMixin, TestCase):
    """A test case wrapped in a transaction."""


@override_settings(**FAST)
class ApiTransactionTestCase(ApiMixin, TransactionTestCase):
    """For tests that need real commits (concurrency, row locks across threads)."""


def clerk_stub(subject='user_abc123', **user):
    """Patch Clerk so no network call is made; returns the patchers' mocks as a namespace."""
    record = {'id': subject, 'email': 'new@example.com', 'email_verified': True, 'username': 'newbie',
              'first_name': 'New', 'last_name': 'Player', **user}
    return (mock.patch('accounts.clerk.clerk_subject', return_value=subject),
            mock.patch('accounts.clerk.fetch_clerk_user', return_value=record))
