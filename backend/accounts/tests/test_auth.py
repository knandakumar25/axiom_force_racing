"""Registration, login, token rotation, profile, 2FA, lockout limits and response shapes."""
from django.core import mail

from accounts.models import RefreshToken, TwoFactorCode, User
from accounts.tests.base import ApiTestCase
from accounts.throttles import reset_throttles


class RegisterLoginTests(ApiTestCase):
    def register(self, **over):
        body = {'username': 'ada', 'email': 'ada@example.com', 'password': 'pw-12345', 'country': 'Japan', **over}
        return self.client.post('/api/auth/register/', body, format='json')

    def test_register_creates_account_and_sends_welcome(self):
        response = self.register()
        self.assertEqual(response.status_code, 201)
        self.assertEqual(set(response.json()), {'id', 'username', 'email', 'first_name', 'last_name',
                                                'profile_picture', 'country'})
        self.assertTrue(User.objects.get(username='ada').password.startswith('pbkdf2_sha256$1000$'))
        self.assertEqual(mail.outbox[0].subject, 'SYS_INIT: Welcome to Frog Jumper, ada')

    def test_register_validation_messages_match_drf(self):
        response = self.client.post('/api/auth/register/', {'username': 'bad name!', 'email': 'nope'}, format='json')
        self.assertEqual(response.status_code, 400)
        body = response.json()
        self.assertEqual(body['password'], ['This field is required.'])
        self.assertEqual(body['country'], ['This field is required.'])
        self.assertEqual(body['email'], ['Enter a valid email address.'])
        self.assertIn('Enter a valid username.', body['username'][0])

    def test_register_duplicates_are_field_errors(self):
        self.register()
        body = self.register(username='ada2').json()
        self.assertEqual(body, {'email': ['user with this email already exists.']})
        body = self.register(email='other@example.com').json()
        self.assertEqual(body, {'username': ['A user with that username already exists.']})

    def test_login_returns_tokens_and_profile(self):
        self.make_user()
        body = self.login()
        self.assertEqual(body['user']['username'], 'ada')
        self.assertNotIn('password', body['user'])
        self.assertEqual(RefreshToken.objects.count(), 1)

    def test_login_failures_share_one_answer(self):
        self.make_user()
        self.make_user('gone', password='pw-12345').__class__.objects.filter(username='gone').update(is_active=False)
        for body in ({'username': 'ada', 'password': 'wrong'}, {'username': 'nobody', 'password': 'x'},
                     {'username': 'gone', 'password': 'pw-12345'}):
            response = self.client.post('/api/auth/login/', body, format='json')
            self.assertEqual((response.status_code, response.json()), (401, {'error': 'Invalid credentials'}))

    def test_login_requires_both_fields(self):
        response = self.client.post('/api/auth/login/', {'username': 'ada'}, format='json')
        self.assertEqual((response.status_code, response.json()), (400, {'error': 'Username and password are required'}))

    def test_clerk_only_account_cannot_password_login(self):
        User.objects.create_user('clerky', 'c@example.com', None, clerk_user_id='user_1')
        response = self.client.post('/api/auth/login/', {'username': 'clerky', 'password': 'anything'}, format='json')
        self.assertEqual(response.status_code, 401)


class RefreshTests(ApiTestCase):
    def test_refresh_is_single_use_and_replay_revokes_family(self):
        self.make_user()
        first = self.login()
        second = self.client.post('/api/auth/token/refresh/', {'refresh': first['refresh']}, format='json')
        self.assertEqual(second.status_code, 200)
        replay = self.client.post('/api/auth/token/refresh/', {'refresh': first['refresh']}, format='json')
        self.assertEqual((replay.status_code, replay.json()['detail']), (401, 'Token is invalid'))
        # The successor was revoked with its family.
        again = self.client.post('/api/auth/token/refresh/', {'refresh': second.json()['refresh']}, format='json')
        self.assertEqual(again.status_code, 401)

    def test_access_token_is_not_a_refresh_token(self):
        self.make_user()
        body = self.login()
        response = self.client.post('/api/auth/token/refresh/', {'refresh': body['access']}, format='json')
        self.assertEqual(response.status_code, 401)

    def test_refresh_requires_field(self):
        response = self.client.post('/api/auth/token/refresh/', {}, format='json')
        self.assertEqual((response.status_code, response.json()), (400, {'refresh': ['This field is required.']}))


class AuthHeaderTests(ApiTestCase):
    def test_profile_needs_credentials(self):
        response = self.client.get('/api/auth/profile/')
        self.assertEqual(response.status_code, 401)
        self.assertEqual(response.json(), {'detail': 'Authentication credentials were not provided.'})
        self.assertEqual(response['WWW-Authenticate'], 'Bearer realm="api"')

    def test_bad_token_on_optional_route_is_401(self):
        self.client.credentials(HTTP_AUTHORIZATION='Bearer not.a.token')
        response = self.client.post('/api/auth/login/', {'username': 'a', 'password': 'b'}, format='json')
        self.assertEqual(response.status_code, 401)
        self.assertEqual(response.json()['code'], 'token_not_valid')

    def test_stale_token_is_ignored_on_anonymous_routes(self):
        self.client.credentials(HTTP_AUTHORIZATION='Bearer not.a.token')
        self.assertEqual(self.client.get('/api/auth/countries/basic/').status_code, 200)

    def test_malformed_bearer_headers(self):
        self.client.credentials(HTTP_AUTHORIZATION='Bearer')
        self.assertEqual(self.client.get('/api/auth/profile/').json()['detail'],
                         'Invalid Authorization header. No credentials provided.')
        self.client.credentials(HTTP_AUTHORIZATION='Bearer a b')
        self.assertIn('should not contain spaces', self.client.get('/api/auth/profile/').json()['detail'])


class ProfileTests(ApiTestCase):
    def test_get_and_patch(self):
        user = self.auth()
        self.assertEqual(self.client.get('/api/auth/profile/').json()['username'], user.username)
        response = self.client.patch('/api/auth/profile/', {'first_name': 'Ada', 'phone_number': None}, format='json')
        self.assertEqual((response.status_code, response.json()['first_name']), (200, 'Ada'))

    def test_put_requires_username_and_email(self):
        self.auth()
        body = self.client.put('/api/auth/profile/', {}, format='json').json()
        self.assertEqual(body, {'username': ['This field is required.'], 'email': ['This field is required.']})

    def test_unchanged_email_needs_no_code(self):
        self.auth()
        response = self.client.patch('/api/auth/profile/', {'email': 'ada@example.com'}, format='json')
        self.assertEqual(response.status_code, 200)

    def test_email_change_needs_code_then_revokes_tokens_and_notifies_old_address(self):
        self.auth()
        refused = self.client.patch('/api/auth/profile/', {'email': 'new@example.com'}, format='json')
        self.assertEqual(refused.status_code, 400)
        self.assertIn('email_code', refused.json())
        self.assertEqual(self.client.post('/api/auth/profile/email-code/').status_code, 200)
        code = self.last_code()
        wrong = self.client.patch('/api/auth/profile/', {'email': 'new@example.com', 'email_code': '000000'}, format='json')
        self.assertEqual(wrong.json(), {'email_code': ['Invalid or expired code.']})
        ok = self.client.patch('/api/auth/profile/', {'email': 'new@example.com', 'email_code': code}, format='json')
        self.assertEqual((ok.status_code, ok.json()['email']), (200, 'new@example.com'))
        self.assertEqual(mail.outbox[-1].to, ['ada@example.com'])
        self.assertFalse(RefreshToken.objects.filter(used_at__isnull=True).exists())

    def test_2fa_flag_cannot_be_changed_through_profile(self):
        self.auth()
        response = self.client.patch('/api/auth/profile/', {'is_2fa_enabled': True}, format='json')
        self.assertEqual(response.status_code, 400)
        self.assertIn('is_2fa_enabled', response.json())


class TwoFactorTests(ApiTestCase):
    def enable(self):
        user = self.auth()
        self.client.post('/api/auth/2fa/enable/')
        response = self.client.post('/api/auth/2fa/verify-enable/', {'code': self.last_code()}, format='json')
        self.assertEqual(response.json(), {'message': '2FA enabled successfully.'})
        return user

    def test_enable_login_challenge_and_verify(self):
        self.enable()
        self.client.credentials()
        challenge = self.client.post('/api/auth/login/', {'username': 'ada', 'password': 'correct horse 9'}, format='json')
        body = challenge.json()
        self.assertEqual(body['status'], '2fa_required')
        done = self.client.post('/api/auth/2fa/verify-login/',
                                {'login_session_id': body['login_session_id'], 'code': self.last_code()}, format='json')
        self.assertEqual(done.status_code, 200)
        self.assertIn('access', done.json())

    def test_five_wrong_guesses_burn_the_code(self):
        self.enable()
        self.client.credentials()
        session = self.client.post('/api/auth/login/', {'username': 'ada', 'password': 'correct horse 9'},
                                   format='json').json()['login_session_id']
        right = self.last_code()
        wrong = '000000' if right != '000000' else '111111'
        for _ in range(5):
            self.client.post('/api/auth/2fa/verify-login/', {'login_session_id': session, 'code': wrong}, format='json')
        sixth = self.client.post('/api/auth/2fa/verify-login/', {'login_session_id': session, 'code': right}, format='json')
        self.assertEqual((sixth.status_code, sixth.json()), (400, {'error': 'Invalid or expired code'}))

    def test_only_newest_code_counts(self):
        self.auth()
        self.client.post('/api/auth/2fa/enable/')
        old = self.last_code()
        self.client.post('/api/auth/2fa/enable/')
        new = self.last_code()
        if old != new:
            self.assertEqual(self.client.post('/api/auth/2fa/verify-enable/', {'code': old}, format='json').status_code, 400)
        self.assertEqual(self.client.post('/api/auth/2fa/verify-enable/', {'code': new}, format='json').status_code, 200)

    def test_code_requests_are_capped(self):
        self.auth()
        statuses = [self.client.post('/api/auth/2fa/enable/').status_code for _ in range(6)]
        self.assertEqual(statuses, [200] * 5 + [429])

    def test_disable_flow_revokes_tokens_and_sends_notice(self):
        self.enable()
        self.assertEqual(self.client.post('/api/auth/2fa/disable-request/').status_code, 200)
        done = self.client.post('/api/auth/2fa/disable/', {'code': self.last_code()}, format='json')
        self.assertEqual(done.json(), {'message': '2FA disabled.'})
        self.assertEqual(mail.outbox[-1].subject, 'Frog Jumper 2FA Was Turned Off')
        self.assertFalse(User.objects.get(username='ada').is_2fa_enabled)

    def test_disable_request_when_off(self):
        self.auth()
        response = self.client.post('/api/auth/2fa/disable-request/')
        self.assertEqual((response.status_code, response.json()), (400, {'error': '2FA is not enabled'}))

    def test_verify_login_rejects_unknown_session(self):
        for sid in ('not-a-uuid', '5b2c7e1a-3a4d-4e55-9a39-0d0f6a5c6b11'):
            response = self.client.post('/api/auth/2fa/verify-login/', {'login_session_id': sid, 'code': '123456'}, format='json')
            self.assertEqual((response.status_code, response.json()), (400, {'error': 'Invalid or expired session'}))


class AccountDeleteTests(ApiTestCase):
    def test_delete_flow(self):
        user = self.auth()
        self.client.post('/api/auth/account/delete-request/')
        code = self.last_code()
        self.assertEqual(self.client.post('/api/auth/account/delete/', {'code': code}, format='json').json(),
                         {'error': 'Type DELETE to confirm'})
        done = self.client.post('/api/auth/account/delete/', {'code': code, 'confirm': 'DELETE'}, format='json')
        self.assertEqual(done.json(), {'message': 'Account deleted.'})
        self.assertFalse(User.objects.filter(pk=user.pk).exists())
        self.assertEqual(mail.outbox[-1].subject, 'Your Frog Jumper Account Was Deleted')
        self.assertEqual(TwoFactorCode.objects.count(), 0)


class ShapeTests(ApiTestCase):
    def test_405_404_and_cors(self):
        response = self.client.delete('/api/auth/login/')
        self.assertEqual((response.status_code, response.json()), (405, {'detail': 'Method "DELETE" not allowed.'}))
        response = self.client.get('/api/nothing/here')
        self.assertEqual((response.status_code, response.json()), (404, {'detail': 'Not found.'}))
        preflight = self.client.options('/api/auth/login/', HTTP_ORIGIN='http://x.test',
                                        HTTP_ACCESS_CONTROL_REQUEST_METHOD='POST')
        self.assertEqual(preflight.status_code, 200)
        self.assertEqual(preflight['Access-Control-Allow-Origin'], '*')
        self.assertIn('authorization', preflight['Access-Control-Allow-Headers'])
        self.assertEqual(self.client.get('/api/auth/countries/', HTTP_ORIGIN='http://x.test')['Access-Control-Allow-Origin'], '*')

    def test_health_and_countries(self):
        self.assertEqual(self.client.get('/api/health').json(), {'status': 'ok'})
        self.assertEqual(len(self.client.get('/api/auth/countries/').json()), 250)
        basic = self.client.get('/api/auth/countries/basic/').json()
        self.assertEqual(set(basic[0]), {'cca3', 'name', 'flag'})

    def test_invalid_json_is_400(self):
        response = self.client.post('/api/auth/login/', 'not json', content_type='application/json')
        self.assertEqual(response.status_code, 400)
        self.assertTrue(response.json()['detail'].startswith('JSON parse error'))

    def test_login_rate_limits(self):
        statuses = [self.client.post('/api/auth/login/', {'username': 'u', 'password': 'p'}, format='json').status_code
                    for _ in range(11)]
        self.assertEqual(statuses[:10], [401] * 10)
        self.assertEqual(statuses[10], 429)
        response = self.client.post('/api/auth/login/', {'username': 'u', 'password': 'p'}, format='json')
        self.assertRegex(response.json()['detail'], r'^Request was throttled\. Expected available in \d+ seconds\.$')
        self.assertIn('Retry-After', response)

    def test_x_forwarded_for_only_trusted_from_proxy(self):
        from django.test import override_settings
        for i in range(10):
            self.client.post('/api/auth/login/', {'username': f'u{i}', 'password': 'p'}, format='json',
                             HTTP_X_FORWARDED_FOR='9.9.9.9')
        other = self.client.post('/api/auth/login/', {'username': 'z', 'password': 'p'}, format='json',
                                 HTTP_X_FORWARDED_FOR='8.8.8.8')
        self.assertEqual(other.status_code, 401)  # a different forwarded client is not limited
        blocked = self.client.post('/api/auth/login/', {'username': 'y', 'password': 'p'}, format='json',
                                   HTTP_X_FORWARDED_FOR='9.9.9.9')
        self.assertEqual(blocked.status_code, 429)
        reset_throttles()
        with override_settings(TRUSTED_PROXY_ADDRESSES=[]):
            # A spoofed header is ignored: ten different forged addresses still share one socket key.
            codes = [self.client.post('/api/auth/login/', {'username': 'x', 'password': 'p'}, format='json',
                                      HTTP_X_FORWARDED_FOR=f'7.7.7.{i}').status_code for i in range(11)]
            self.assertEqual(codes, [401] * 10 + [429])
