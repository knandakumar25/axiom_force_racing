"""Account views under `/api/auth/`: register, password login, token refresh, profile, 2FA and
the country lists. Paths, bodies and status codes match the Express and Django versions, except
for the owner-approved security changes noted on each view.

Rate limits (2026-11-15 EGM review, issue 1): login, register, 2fa/verify-login and token/refresh
per client IP; login also per username; every emailed code per user and purpose
(`twofactor.create_code`). Account deletion (2026-11-18): `account/delete-request/` emails a code
and `account/delete/` deletes the account with it.
"""
import logging

from django.db import IntegrityError, connection, transaction
from django.http import JsonResponse
from rest_framework.permissions import IsAuthenticated
from rest_framework.response import Response

from . import account_deletion, emails, passwords, tokens, twofactor, users
from .auth import OptionalBearerAuthentication, SignedInAuthentication
from .base import ApiView, body_of
from .countries import basic_countries, load_countries
from .errors import ApiError, FieldErrors, MESSAGES
from .models import TwoFactorCode, User
from .throttles import AuthPerIpThrottle, LoginPerUserThrottle

logger = logging.getLogger(__name__)


def not_found(request, *args, **kwargs):
    """JSON 404 for any path no view matches."""
    return JsonResponse({'detail': 'Not found.'}, status=404)


class HealthView(ApiView):
    """GET /api/health: 200 when the database answers."""

    def get(self, request):
        try:
            with connection.cursor() as cursor:
                cursor.execute('SELECT 1')
        except Exception:
            return Response({'status': 'database_unavailable'}, status=503)
        response = Response({'status': 'ok'})
        response['Cache-Control'] = 'no-store'
        return response


class RegisterView(ApiView):
    """POST register/: create a password account; 201 with the new profile (no password)."""

    authentication_classes = [OptionalBearerAuthentication]
    early_throttle_classes = (AuthPerIpThrottle,)

    def post(self, request):
        fields = users.validate_registration(body_of(request))
        try:
            with transaction.atomic():
                user = users.create_user(fields, fields['password'])
        except IntegrityError as error:
            raise users.conflict_error(error) from error
        emails.send_welcome_email(user)
        return Response({'id': user.id, 'username': user.username, 'email': user.email,
                         'first_name': user.first_name, 'last_name': user.last_name,
                         'profile_picture': user.profile_picture, 'country': user.country}, status=201)


class LoginView(ApiView):
    """POST login/: username and password. Returns tokens and the profile, or a 2FA challenge.

    An unknown user, a wrong password and an inactive account all get the same 401
    "Invalid credentials", after the same amount of hashing work."""

    authentication_classes = [OptionalBearerAuthentication]
    early_throttle_classes = (AuthPerIpThrottle, LoginPerUserThrottle)

    def post(self, request):
        data = body_of(request)
        username, password = data.get('username'), data.get('password')
        if not username or not password:
            return Response({'error': 'Username and password are required'}, status=400)
        user = User.objects.filter(username=username).first() if isinstance(username, str) else None
        ok = False
        if user is not None and passwords.is_checkable(user.password):
            ok = passwords.check(str(password), user.password) and user.is_active
        else:
            passwords.check(str(password), passwords.decoy())
        if not ok:
            return Response({'error': 'Invalid credentials'}, status=401)
        if user.is_2fa_enabled:
            code, session_id = twofactor.create_code(user.id, 'login')
            emails.two_factor_email(user, code, 'login').send()
            return Response({'status': '2fa_required', 'login_session_id': str(session_id)})
        pair = tokens.issue_token_pair(user.id)
        return Response({'refresh': pair['refresh'], 'access': pair['access'], 'user': user.profile()})


class TokenRefreshView(ApiView):
    """POST token/refresh/: trade a refresh token for a new pair. Each refresh token works once;
    replaying a used one signs out its whole sign-in family (see `tokens.rotate_refresh_token`)."""

    early_throttle_classes = (AuthPerIpThrottle,)

    def post(self, request):
        errors = FieldErrors()
        refresh = users.read_string(errors, 'refresh', body_of(request).get('refresh', users._UNSET),
                                    required=True, trim=False)
        errors.raise_if_any()
        return Response(tokens.rotate_refresh_token(refresh))


class SignedInView(ApiView):
    """Base for views that need a signed-in user (Bearer, or the website's Clerk session)."""

    authentication_classes = [SignedInAuthentication]
    permission_classes = [IsAuthenticated]


class ProfileView(SignedInView):
    """GET/PUT/PATCH profile/: the signed-in user's profile.

    Changing the email needs `email_code`, a code mailed to the current address by
    POST profile/email-code/. Afterwards the old address gets a notice and all refresh tokens are
    revoked (issue 5), so a stolen access token cannot quietly redirect future 2FA codes."""

    def get(self, request):
        return Response(request.user.profile())

    def _edit(self, request, partial):
        user = request.user
        data = body_of(request)
        changes = users.validate_profile_update(user, data, partial)
        email_changing = 'email' in changes
        if email_changing:
            code = data.get('email_code')
            if not (code and twofactor.verify_code(user.id, code, 'email_change')):
                raise ApiError(400, {'email_code': [
                    'Invalid or expired code.' if code else
                    'Request a code with /api/auth/profile/email-code/ and send it as email_code to change your email.']})
        old_email = user.email
        updated = users.update_user(user, changes)
        if email_changing:
            tokens.revoke_all_refresh_tokens(user.id)
            emails.send_security_notice(old_email, 'email_changed', updated.email)
        return Response(updated.profile())

    def put(self, request):
        return self._edit(request, False)

    def patch(self, request):
        return self._edit(request, True)


class CodeRequestView(SignedInView):
    """Base for POST views that email a code to the signed-in user for one `purpose`."""

    purpose = ''

    def pre_check(self, request):
        """Hook: return a Response to refuse the request before a code is issued."""
        return None

    def post(self, request):
        refused = self.pre_check(request)
        if refused is not None:
            return refused
        code, _ = twofactor.create_code(request.user.id, self.purpose)
        emails.two_factor_email(request.user, code, self.purpose).send()
        return Response({'message': 'Verification code sent to ' + (
            'your current email.' if self.purpose == 'email_change' else 'your email.')})


class EmailChangeCodeView(CodeRequestView):
    """POST profile/email-code/: mail a code to the current address, needed to change it."""

    purpose = 'email_change'


class TwoFactorEnableView(CodeRequestView):
    """POST 2fa/enable/: email an opt-in code to the signed-in user."""

    purpose = 'opt_in'


class TwoFactorDisableRequestView(CodeRequestView):
    """POST 2fa/disable-request/: email a code that confirms turning 2FA off (issue 5)."""

    purpose = 'opt_out'

    def pre_check(self, request):
        if not request.user.is_2fa_enabled:
            return Response({'error': '2FA is not enabled'}, status=400)
        return None


class AccountDeleteRequestView(CodeRequestView):
    """POST account/delete-request/: email a code that confirms deleting the account. Works for
    password and Clerk-only accounts alike, because it needs only the account's email."""

    purpose = 'delete_account'


class TwoFactorVerifyEnableView(SignedInView):
    """POST 2fa/verify-enable/: turn 2FA on with the emailed opt-in code."""

    def post(self, request):
        code = body_of(request).get('code')
        if not code:
            return Response({'error': 'Code is required'}, status=400)
        if twofactor.verify_code(request.user.id, code, 'opt_in'):
            User.objects.filter(pk=request.user.id).update(is_2fa_enabled=True)
            return Response({'message': '2FA enabled successfully.'})
        return Response({'error': 'Invalid or expired code'}, status=400)


class TwoFactorDisableView(SignedInView):
    """POST 2fa/disable/: turn 2FA off with the emailed code. Afterwards all refresh tokens are
    revoked and the account's address gets a notice (issue 5)."""

    def post(self, request):
        code = body_of(request).get('code')
        if not code:
            return Response({'error': 'Code is required'}, status=400)
        if twofactor.verify_code(request.user.id, code, 'opt_out'):
            User.objects.filter(pk=request.user.id).update(is_2fa_enabled=False)
            tokens.revoke_all_refresh_tokens(request.user.id)
            emails.send_security_notice(request.user.email, '2fa_off')
            return Response({'message': '2FA disabled.'})
        return Response({'error': 'Invalid or expired code'}, status=400)


class AccountDeleteView(SignedInView):
    """POST account/delete/: permanently delete the account with the emailed code and the typed
    word DELETE. Removes the account and its linked rows in one transaction, then sends a notice
    to the old address and asks Clerk to delete the sign-in identity (retried hourly if Clerk is
    unreachable). The account's game saves are deleted with it."""

    def post(self, request):
        data = body_of(request)
        if not data.get('code'):
            return Response({'error': 'Code is required'}, status=400)
        if data.get('confirm') != 'DELETE':
            return Response({'error': 'Type DELETE to confirm'}, status=400)
        if not twofactor.verify_code(request.user.id, data['code'], 'delete_account'):
            return Response({'error': 'Invalid or expired code'}, status=400)
        result = account_deletion.delete_account(request.user.id)
        if result['deleted']:
            emails.send_security_notice(result['email'], 'account_deleted')
            if result['clerk_user_id']:
                try:  # one immediate try; a failure stays queued for the hourly cleanup
                    account_deletion.process_clerk_deletions(only_id=result['clerk_user_id'])
                except Exception:
                    logger.exception('Clerk deletion attempt failed')
        return Response({'message': 'Account deleted.'})


class TwoFactorVerifyLoginView(ApiView):
    """POST 2fa/verify-login/: finish a 2FA login with the emailed code; returns tokens."""

    authentication_classes = [OptionalBearerAuthentication]
    early_throttle_classes = (AuthPerIpThrottle,)

    def post(self, request):
        data = body_of(request)
        session_id, code = data.get('login_session_id'), data.get('code')
        if not session_id or not code:
            return Response({'error': 'login_session_id and code are required'}, status=400)
        owner = None
        if twofactor.is_uuid(session_id):
            owner = TwoFactorCode.objects.filter(session_id=session_id, is_verified=False,
                                                 purpose='login').values_list('user_id', flat=True).first()
        if owner is None:
            return Response({'error': 'Invalid or expired session'}, status=400)
        user = User.objects.filter(pk=owner).first()
        if user and user.is_active and twofactor.verify_code(user.id, code, 'login', session_id):
            pair = tokens.issue_token_pair(user.id)
            return Response({'refresh': pair['refresh'], 'access': pair['access'], 'user': user.profile()})
        return Response({'error': 'Invalid or expired code'}, status=400)


class CountriesView(ApiView):
    """GET countries/: the full dataset (the account page needs `idd`). No auth."""

    def get(self, request):
        return Response(load_countries())


class BasicCountriesView(ApiView):
    """GET countries/basic/: cca3, name.common and flag only (onboarding). No auth."""

    def get(self, request):
        return Response(basic_countries())
