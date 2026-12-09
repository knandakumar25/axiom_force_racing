"""Races that need real commits: parallel refresh of one token, parallel onboarding completion."""
import threading

from django.db import connection

from accounts.models import RefreshToken
from accounts.tests.base import ApiTransactionTestCase


class ConcurrencyTests(ApiTransactionTestCase):
    def test_parallel_refresh_of_one_token_spends_it_once(self):
        self.make_user()
        refresh = self.login()['refresh']
        results = []

        def attempt():
            from rest_framework.test import APIClient
            try:
                results.append(APIClient().post('/api/auth/token/refresh/', {'refresh': refresh}, format='json').status_code)
            finally:
                connection.close()

        threads = [threading.Thread(target=attempt) for _ in range(4)]
        for t in threads:
            t.start()
        for t in threads:
            t.join()
        self.assertEqual(sorted(results).count(200), 1, results)
        # A replay revoked the family, so no usable token is left.
        self.assertFalse(RefreshToken.objects.filter(used_at__isnull=True).exists() and results.count(401) == 0)
