"""Browser sign-in (device-code flow), onboarding, Clerk parsing and the Resend mail backend."""
import json
from datetime import timedelta
from unittest import mock

import jwt
from cryptography.hazmat.primitives.asymmetric import rsa
from django.core import mail
from django.test import override_settings
from django.utils import timezone

from accounts import clerk
from accounts.mail import ResendEmailBackend, resend_payload
from accounts.models import BrowserSession, PendingRegistration, User
from accounts.tests.base import ApiTestCase, clerk_stub


class BrowserFlowTests(ApiTestCase):
    def start(self, **body):
        response = self.client.post('/api/auth/browser-start/', body, format='json')
        self.assertEqual(response.status_code, 200, response.content)
        return response.json()

    def test_full_flow_returns_tokens_once(self):
        user = self.make_user()
        started = self.start()
        self.assertIn('session_id=' + started['session_id'], started['auth_url'])
        self.assertEqual(BrowserSession.objects.get().secret_hash, __import__('hashlib').sha256(
            started['secret'].encode()).hexdigest())
        poll = {'session_id': started['session_id'], 'secret': started['secret']}
        self.assertEqual(self.client.post('/api/auth/browser-poll/', poll, format='json').json(), {'status': 'pending'})
        access = self.login(user.username)['access']
        self.client.credentials(HTTP_AUTHORIZATION=f'Bearer {access}')
        confirmed = self.client.post('/api/auth/browser-confirm/', {'session_id': started['session_id']}, format='json')
        self.assertEqual(confirmed.json(), {'status': 'authorized'})
        again = self.client.post('/api/auth/browser-confirm/', {'session_id': started['session_id']}, format='json')
        self.assertEqual((again.status_code, again.json()), (409, {'error': 'already_authorized'}))
        self.client.credentials()
        done = self.client.post('/api/auth/browser-poll/', poll, format='json')
        self.assertEqual(done.status_code, 200)
        self.assertEqual(done.json()['user']['username'], 'ada')
        self.assertEqual(done['Cache-Control'], 'no-store')
        spent = self.client.post('/api/auth/browser-poll/', poll, format='json')
        self.assertEqual((spent.status_code, spent.json()), (410, {'error': 'request_expired'}))

    def test_poll_needs_the_secret(self):
        started = self.start()
        response = self.client.post('/api/auth/browser-poll/', {'session_id': started['session_id'], 'secret': 'x'}, format='json')
        self.assertEqual(response.status_code, 410)

    def test_confirm_needs_sign_in_and_rejects_expired(self):
        started = self.start()
        response = self.client.post('/api/auth/browser-confirm/', {'session_id': started['session_id']}, format='json')
        self.assertEqual((response.status_code, response.json()), (403, {'detail': 'Sign in to approve this request'}))
        BrowserSession.objects.update(expires_at=timezone.now() - timedelta(seconds=1))
        self.auth()
        response = self.client.post('/api/auth/browser-confirm/', {'session_id': started['session_id']}, format='json')
        self.assertEqual(response.status_code, 410)

    def test_cancel_and_invalid_start(self):
        started = self.start(intent='signup', locale='ja-JP')
        body = {'session_id': started['session_id'], 'secret': started['secret']}
        self.assertEqual(self.client.post('/api/auth/browser-cancel/', body, format='json').json(), {'status': 'cancelled'})
        self.assertEqual(self.client.post('/api/auth/browser-poll/', body, format='json').status_code, 410)
        bad = self.client.post('/api/auth/browser-start/', {'intent': 'hack'}, format='json')
        self.assertEqual((bad.status_code, bad.json()), (400, {'error': 'invalid_request'}))

    def test_confirm_with_clerk_token(self):
        User.objects.create_user('cl', 'cl@example.com', None, clerk_user_id='user_abc123')
        started = self.start()
        subject, _ = clerk_stub('user_abc123')
        with subject:
            response = self.client.post('/api/auth/browser-confirm/',
                                        {'session_id': started['session_id'], 'clerk_token': 't'}, format='json')
        self.assertEqual(response.json(), {'status': 'authorized'})
        started2 = self.start()
        subject, _ = clerk_stub('user_unknown1')
        with subject:
            response = self.client.post('/api/auth/browser-confirm/',
                                        {'session_id': started2['session_id'], 'clerk_token': 't'}, format='json')
        self.assertEqual((response.status_code, response.json()), (409, {'error': 'onboarding_required'}))

    def test_browser_routes_are_throttled(self):
        with override_settings(BROWSER_THROTTLE_PER_MINUTE=2):
            codes = [self.client.post('/api/auth/browser-start/', {}, format='json').status_code for _ in range(3)]
        self.assertEqual(codes, [200, 200, 429])


class OnboardingTests(ApiTestCase):
    def start(self, **body):
        body.setdefault('clerk_user_id', 'user_abc123')
        return self.client.post('/api/auth/onboarding/start/', body, format='json')

    def token_from_mail(self):
        return mail.outbox[-1].body.split('?token=')[1].split()[0]

    def test_start_sends_link_and_never_returns_token(self):
        _, fetch = clerk_stub()
        with fetch:
            response = self.start()
        body = response.json()
        self.assertEqual((response.status_code, body['status'], body['email']), (200, 'email_sent', 'n***@example.com'))
        self.assertNotIn('token', json.dumps(body))
        pending = PendingRegistration.objects.get()
        self.assertEqual(len(pending.token_hash), 64)
        self.assertNotIn(pending.token_hash, mail.outbox[0].body)

    def test_start_check_order(self):
        _, fetch = clerk_stub()
        self.assertEqual(self.start(clerk_user_id='../x').json(), {'error': 'invalid_clerk_user_id'})
        with override_settings(CLERK_SECRET_KEY=''):
            self.assertEqual(self.start().json(), {'error': 'clerk_not_configured'})
        with fetch:
            self.start()
            cooldown = self.start().json()
        self.assertEqual(cooldown['status'], 'already_sent')
        self.assertEqual(len(mail.outbox), 1)

    def test_start_failure_modes(self):
        for error, status, code in ((clerk.ClerkUserNotFound(), 404, 'unknown_clerk_user'),
                                    (clerk.ClerkUnavailable(), 502, 'clerk_unreachable'),
                                    (clerk.ClerkAPIError(), 502, 'clerk_error')):
            with mock.patch('accounts.clerk.fetch_clerk_user', side_effect=error):
                response = self.start()
            self.assertEqual((response.status_code, response.json()), (status, {'error': code}))
        for override, code in (({'email': ''}, 'clerk_email_missing'), ({'email_verified': False}, 'email_not_verified')):
            _, fetch = clerk_stub(**override)
            with fetch:
                self.assertEqual(self.start().json(), {'error': code})

    def test_failed_mail_keeps_nothing(self):
        _, fetch = clerk_stub()
        with fetch, mock.patch('django.core.mail.EmailMultiAlternatives.send', side_effect=OSError('down')):
            response = self.start()
        self.assertEqual((response.status_code, response.json()), (502, {'error': 'email_send_failed'}))
        self.assertEqual(PendingRegistration.objects.count(), 0)

    def test_caps(self):
        _, fetch = clerk_stub()
        with fetch, override_settings(ONBOARDING_GLOBAL_HOURLY_LIMIT=1):
            self.start()
            self.assertEqual(self.start(clerk_user_id='user_other1').json(), {'error': 'rate_limited'})
        PendingRegistration.objects.all().delete()
        with fetch, override_settings(ONBOARDING_IP_HOURLY_LIMIT=1):
            self.start()
            self.assertEqual(self.start(clerk_user_id='user_other1').json(), {'error': 'rate_limited'})

    def test_complete_creates_account_once(self):
        _, fetch = clerk_stub()
        with fetch:
            self.start()
        token = self.token_from_mail()
        valid = self.client.get('/api/auth/onboarding/validate-token/', {'token': token})
        self.assertEqual((valid.status_code, valid.json()['status']), (200, 'valid'))
        bad = self.client.post('/api/auth/onboarding/complete/',
                               {'token': token, 'country': 'Atlantis', 'date_of_birth': '2024-02-30'}, format='json')
        self.assertEqual(bad.json(), {'country': ['Unknown country.'],
                                      'date_of_birth': ['Date has wrong format. Use one of these formats instead: YYYY-MM-DD.']})
        done = self.client.post('/api/auth/onboarding/complete/',
                                {'token': token, 'country': 'Japan', 'date_of_birth': '2000-01-31'}, format='json')
        self.assertEqual(done.status_code, 200, done.content)
        body = done.json()
        self.assertEqual((body['user']['username'], body['user']['country']), ('newbie', 'Japan'))
        self.assertIsNone(body['browser_session_id'])
        user = User.objects.get(username='newbie')
        self.assertFalse(user.has_usable_password())
        self.assertEqual(user.clerk_user_id, 'user_abc123')
        replay = self.client.post('/api/auth/onboarding/complete/',
                                  {'token': token, 'country': 'Japan', 'date_of_birth': '2000-01-31'}, format='json')
        self.assertEqual((replay.status_code, replay.json()), (409, {'error': 'already_completed'}))
        self.assertEqual(self.client.get('/api/auth/onboarding/validate-token/', {'token': token}).status_code, 409)

    def test_complete_expired_and_unknown_tokens(self):
        self.assertEqual(self.client.get('/api/auth/onboarding/validate-token/').json(), {'error': 'token_required'})
        self.assertEqual(self.client.get('/api/auth/onboarding/validate-token/', {'token': 'zzz'}).status_code, 404)
        _, fetch = clerk_stub()
        with fetch:
            self.start()
        PendingRegistration.objects.update(expires_at=timezone.now() - timedelta(seconds=1))
        response = self.client.post('/api/auth/onboarding/complete/', {
            'token': self.token_from_mail(), 'country': 'Japan', 'date_of_birth': '2000-01-01'}, format='json')
        self.assertEqual((response.status_code, response.json()), (410, {'error': 'token_expired'}))

    def test_username_is_made_unique(self):
        self.make_user('newbie', email='taken@example.com')
        _, fetch = clerk_stub()
        with fetch:
            self.start()
        self.client.post('/api/auth/onboarding/complete/', {
            'token': self.token_from_mail(), 'country': 'Japan', 'date_of_birth': '2000-01-01'}, format='json')
        self.assertTrue(User.objects.filter(username='newbie_1').exists())

    def test_game_request_rides_along_and_needs_identity_proof(self):
        started = self.client.post('/api/auth/browser-start/', {}, format='json').json()
        subject, fetch = clerk_stub()
        with mock.patch('accounts.clerk.clerk_subject', return_value='user_someoneelse'), fetch:
            mismatch = self.start(session_id=started['session_id'], clerk_token='t')
        self.assertEqual((mismatch.status_code, mismatch.json()), (403, {'error': 'identity_mismatch'}))
        with subject, fetch:
            self.start(session_id=started['session_id'], clerk_token='t')
        done = self.client.post('/api/auth/onboarding/complete/', {
            'token': self.token_from_mail(), 'country': 'Japan', 'date_of_birth': '2000-01-01'}, format='json').json()
        self.assertEqual(done['browser_session_id'], started['session_id'])
        self.assertEqual(done['browser_locale'], 'en-US')


class ClerkAndMailTests(ApiTestCase):
    def test_parse_clerk_user_prefers_primary_then_verified(self):
        payload = {'id': 'user_1', 'primary_email_address_id': 'b', 'username': 'u', 'first_name': 'F',
                   'email_addresses': [{'id': 'a', 'email_address': 'a@x.co', 'verification': {'status': 'verified'}},
                                       {'id': 'b', 'email_address': 'b@x.co', 'verification': {'status': 'unverified'}}]}
        parsed = clerk.parse_clerk_user(payload)
        self.assertEqual((parsed['email'], parsed['email_verified']), ('b@x.co', False))
        del payload['primary_email_address_id']
        self.assertEqual(clerk.parse_clerk_user(payload)['email'], 'a@x.co')

    def test_fetch_and_delete_use_the_http_helper(self):
        with mock.patch('accounts.http.request', return_value=(200, json.dumps({'id': 'user_1', 'email_addresses': []}))) as call:
            self.assertEqual(clerk.fetch_clerk_user('user_1')['id'], 'user_1')
        self.assertEqual(call.call_args.args[:2], ('https://api.clerk.com/v1/users/user_1', 'GET'))
        with mock.patch('accounts.http.request', return_value=(404, '')):
            self.assertEqual(clerk.delete_clerk_user('user_1'), 'already_gone')
            with self.assertRaises(clerk.ClerkUserNotFound):
                clerk.fetch_clerk_user('user_1')
        with mock.patch('accounts.http.request', side_effect=OSError('dns')):
            with self.assertRaises(clerk.ClerkUnavailable):
                clerk.fetch_clerk_user('user_1')
        with mock.patch('accounts.http.request') as call:
            self.assertEqual(clerk.delete_clerk_user('../bad'), 'already_gone')
            call.assert_not_called()

    def test_clerk_subject_verifies_rs256_claims(self):
        key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        now = int(timezone.now().timestamp())
        claims = {'iss': 'https://clerk.test', 'sub': 'user_abc123', 'azp': 'http://localhost:5173',
                  'exp': now + 60, 'iat': now, 'nbf': now - 1}

        def sign(**over):
            return jwt.encode({**claims, **over}, key, algorithm='RS256')

        self.assertEqual(clerk.clerk_subject(sign(), key=key.public_key()), 'user_abc123')
        for token in (sign(azp='http://evil.test'), sign(sts='pending'), sign(iss='https://other'),
                      sign(sub='org_1'), sign(exp=now - 10), 'garbage'):
            with self.assertRaises(Exception) as caught:
                clerk.clerk_subject(token, key=key.public_key())
            self.assertEqual((caught.exception.status, caught.exception.body), (403, {'detail': 'Invalid Clerk session'}))

    def test_signed_in_routes_accept_clerk_scheme(self):
        user = User.objects.create_user('cl', 'cl@example.com', None, clerk_user_id='user_abc123')
        with mock.patch('accounts.clerk.clerk_subject', return_value='user_abc123'):
            response = self.client.get('/api/auth/profile/', HTTP_AUTHORIZATION='Clerk sometoken')
        self.assertEqual((response.status_code, response.json()['id']), (200, user.id))
        with mock.patch('accounts.clerk.clerk_subject', return_value='user_nobody1'):
            response = self.client.get('/api/auth/profile/', HTTP_AUTHORIZATION='Clerk sometoken')
        self.assertEqual((response.status_code, response.json()), (403, {'error': 'onboarding_required'}))
        self.assertEqual(self.client.get('/api/auth/profile/', HTTP_AUTHORIZATION='Clerk').status_code, 401)

    def test_resend_backend_payload_and_errors(self):
        message = mail.EmailMultiAlternatives('Hi', 'text body', 'Axiom <a@x.co>', ['to@x.co'])
        message.attach_alternative('<b>hi</b>', 'text/html')
        payload = resend_payload(message)
        self.assertEqual(payload, {'from': 'Axiom <a@x.co>', 'to': ['to@x.co'], 'subject': 'Hi',
                                   'html': '<b>hi</b>', 'text': 'text body'})
        backend = ResendEmailBackend(api_key='re_key')
        with mock.patch('accounts.http.request', return_value=(200, '{"id": "abc"}')) as call:
            self.assertEqual(backend.send_messages([message]), 1)
        self.assertEqual(call.call_args.args[2]['Authorization'], 'Bearer re_key')
        with mock.patch('accounts.http.request', return_value=(403, 'domain not verified')):
            with self.assertRaisesMessage(Exception, 'HTTP 403'):
                backend.send_messages([message])
            self.assertEqual(ResendEmailBackend(api_key='k', fail_silently=True).send_messages([message]), 0)
        with self.assertRaisesMessage(Exception, 'RESEND_API_KEY'):
            ResendEmailBackend(api_key='').send_messages([message])

    def test_html_is_escaped_in_emails(self):
        from accounts import emails
        user = type('U', (), {'username': '<script>x</script>', 'email': 'a@b.co'})()
        html = emails.welcome_email(user).alternatives[0][0]
        self.assertNotIn('<script>', html)
        self.assertIn('&lt;SCRIPT&gt;', html)
