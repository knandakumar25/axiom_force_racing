"""Email-gated onboarding: Clerk signup -> country and date of birth -> game account.

    POST /api/auth/onboarding/start/          email a one-time link
    GET  /api/auth/onboarding/validate-token/ is the link still good? (does not use it up)
    POST /api/auth/onboarding/complete/       create the account, return tokens

Clerk owns the credentials. The account is created only at `complete`, and only by someone who
opened the emailed link: the token travels in the email alone and is stored as a SHA-256 hash, so
`start` never returns it. A game sign-in request can ride along (its public id and locale survive
to `complete`), but approving the game is still a separate click.

None of these views authenticate, so a stale website token never blocks them. The checks in
`start` run in a fixed order, cheapest and safest first (see the numbered steps).
"""
import logging
import re
import secrets
from datetime import date, timedelta

from django.conf import settings
from django.db import IntegrityError, transaction
from django.db.models import Sum
from django.utils import timezone
from rest_framework.response import Response

from . import clerk, emails, tokens, users
from .base import ApiView, body_of
from .browser import live_request, sha256_hex
from .countries import country_common_names
from .errors import FieldErrors, MESSAGES
from .models import PendingRegistration, User
from .throttles import client_ip

logger = logging.getLogger(__name__)
_DISALLOWED_USERNAME_CHARS = re.compile(r'[^\w.@+-]')


def mask_email(email):
    """`a***@example.com`: enough for the user to recognise the address, not enough to leak it."""
    at = email.find('@')
    if at < 0 or at == len(email) - 1:
        return '***'
    local, domain = email[:at], email[at + 1:]
    return f'*@{domain}' if len(local) <= 1 else f'{local[0]}***@{domain}'


def sends_last_hour(ip=None):
    """Upper bound on onboarding emails sent in the last hour, optionally from one IP. Sums
    `sent_count` of every row touched in the window, which over-counts on purpose: these numbers
    only gate rate limits, where erring high is safe."""
    rows = PendingRegistration.objects.filter(last_sent_at__gte=timezone.now() - timedelta(hours=1))
    if ip is not None:
        rows = rows.filter(request_ip=ip)
    return rows.aggregate(total=Sum('sent_count'))['total'] or 0


def derive_username(pending):
    """A unique username for the new account: the Clerk username, else the email's local part,
    reduced to the allowed characters, else "operator"; `_1`, `_2`, ... added on a clash."""
    base = (pending.clerk_username or '').strip() or pending.email.split('@')[0]
    base = (_DISALLOWED_USERNAME_CHARS.sub('', base) or 'operator')[:150]
    name, counter = base, 0
    while User.objects.filter(username=name).exists():
        counter += 1
        suffix = f'_{counter}'
        name = base[:150 - len(suffix)] + suffix
    return name


def validate_completion(data):
    """Validate the `complete` body; raises 400. Returns `(token, country, date_of_birth)`."""
    errors = FieldErrors()
    token = users.read_string(errors, 'token', data.get('token', users._UNSET), required=True)
    country = users.read_string(errors, 'country', data.get('country', users._UNSET), required=True, max_length=100)
    if country is not None and country not in country_common_names():
        errors.add('country', 'Unknown country.')
    dob = None
    if 'date_of_birth' not in data:
        errors.add('date_of_birth', MESSAGES['required'])
    elif data['date_of_birth'] is None:
        errors.add('date_of_birth', MESSAGES['null'])
    else:
        text = str(data['date_of_birth']).strip()
        try:
            parsed = date.fromisoformat(text) if re.fullmatch(r'\d{4}-\d{2}-\d{2}', text) else None
        except ValueError:  # an impossible day such as 2024-02-30
            parsed = None
        if parsed is None:
            errors.add('date_of_birth', MESSAGES['date_invalid'])
        elif parsed > timezone.now().date():
            errors.add('date_of_birth', 'Date of birth cannot be in the future.')
        elif parsed.year < 1900:
            errors.add('date_of_birth', 'Date of birth is not plausible.')
        else:
            dob = parsed  # No age gate: sanity checks only, by decision.
    errors.raise_if_any()
    return token, country, dob


class OnboardingStartView(ApiView):
    """POST onboarding/start/: email a one-time registration link to a verified Clerk user."""

    def post(self, request):
        body = body_of(request)
        clerk_user_id = body.get('clerk_user_id')

        def fail(status, error):
            return Response({'error': error}, status=status)

        # 1. A game request may join only with proof of the same Clerk identity.
        browser_session = None
        if body.get('session_id'):
            if clerk.clerk_subject(body.get('clerk_token') or '') != clerk_user_id:
                return fail(403, 'identity_mismatch')
            with transaction.atomic():
                browser_session = live_request(body)
            if browser_session is None:
                return fail(410, 'request_expired')
        # 2. A made-up id never reaches the network.
        if not clerk.is_valid_user_id(clerk_user_id):
            return fail(400, 'invalid_clerk_user_id')
        # 3. Without a key the endpoint is inert.
        if not settings.CLERK_SECRET_KEY:
            return fail(503, 'clerk_not_configured')
        # 4. Global cap first: the billing circuit breaker, checked before any Clerk call.
        if sends_last_hour() >= settings.ONBOARDING_GLOBAL_HOURLY_LIMIT:
            return fail(429, 'rate_limited')
        # 5. A finished registration cannot start again.
        existing = PendingRegistration.objects.filter(clerk_user_id=clerk_user_id).first()
        if existing and existing.completed_at:
            return fail(409, 'already_registered')
        # 6. Per-IP cap.
        ip = client_ip(request)
        if ip and sends_last_hour(ip) >= settings.ONBOARDING_IP_HOURLY_LIMIT:
            return fail(429, 'rate_limited')
        # 7. Ask Clerk for the user.
        try:
            clerk_user = clerk.fetch_clerk_user(clerk_user_id)
        except clerk.ClerkUserNotFound:
            return fail(404, 'unknown_clerk_user')
        except clerk.ClerkUnavailable:
            # Usually this machine, not Clerk: TLS interception by antivirus software, for example.
            return fail(502, 'clerk_unreachable')
        except clerk.ClerkError:
            return fail(502, 'clerk_error')
        # 8. Only a verified mailbox gets an account-creation link.
        if not clerk_user['email']:
            return fail(403, 'clerk_email_missing')
        if not clerk_user['email_verified']:
            return fail(403, 'email_not_verified')
        # 9. Already linked to an account. Whether another account uses this email is deliberately
        #    not checked here (that would reveal registered addresses); `complete` handles it.
        if User.objects.filter(clerk_user_id=clerk_user_id).exists():
            return fail(409, 'already_registered')

        # 10. Inside the cooldown: attach the game request if given, but do not mail again.
        now = timezone.now()
        cooldown = settings.ONBOARDING_RESEND_COOLDOWN
        if existing and existing.last_sent_at:
            if browser_session is not None:
                PendingRegistration.objects.filter(pk=existing.pk).update(browser_session=browser_session)
            elapsed = (now - existing.last_sent_at).total_seconds()
            if elapsed < cooldown:
                return Response({'status': 'already_sent', 'email': mask_email(existing.email),
                                 'expires_at': existing.expires_at, 'retry_after': int(cooldown - elapsed)})
        # 11. Lifetime send cap per registration.
        if existing and existing.sent_count >= settings.ONBOARDING_MAX_SENDS:
            return fail(429, 'too_many_sends')

        # 12. Mail BEFORE saving: a failed send leaves the previous row (and its live link) alone,
        #     and the cooldown and cap count deliveries only.
        raw_token = secrets.token_urlsafe(32)
        expires_at = now + timedelta(hours=settings.ONBOARDING_TOKEN_TTL_HOURS)
        try:
            emails.onboarding_email(clerk_user['email'], raw_token, clerk_user['first_name']).send(fail_silently=False)
        except Exception:
            logger.exception('Failed to send onboarding email to %s', clerk_user['email'])
            return fail(502, 'email_send_failed')

        # 13. Rotate the stored token (a hash cannot be re-sent; rotating kills the old link) or
        #     insert the first row.
        values = dict(email=clerk_user['email'], token_hash=sha256_hex(raw_token), first_name=clerk_user['first_name'],
                      last_name=clerk_user['last_name'], clerk_username=clerk_user['username'], request_ip=ip,
                      last_sent_at=now, expires_at=expires_at, browser_session=browser_session)
        if existing:
            for name, value in values.items():
                setattr(existing, name, value)
            existing.sent_count += 1
            existing.save()
            pending = existing
        else:
            try:
                with transaction.atomic():
                    pending = PendingRegistration.objects.create(clerk_user_id=clerk_user_id, sent_count=1, **values)
            except IntegrityError:
                # A parallel first request won the insert; our link was never stored, so it is
                # already dead. Report what the cooldown would, not a 500.
                return Response({'status': 'already_sent', 'email': mask_email(clerk_user['email']),
                                 'retry_after': cooldown})
        # 14. The token is never in the response: that would bypass the mailbox check.
        return Response({'status': 'email_sent', 'email': mask_email(pending.email), 'expires_at': pending.expires_at})


class OnboardingValidateTokenView(ApiView):
    """GET onboarding/validate-token/?token=: report whether the link is usable, without using it."""

    def get(self, request):
        raw = request.query_params.get('token') or ''
        if not raw:
            return Response({'error': 'token_required'}, status=400)
        pending = PendingRegistration.objects.select_related('browser_session').filter(
            token_hash=sha256_hex(raw)).first()
        if pending is None:
            return Response({'error': 'invalid_token'}, status=404)
        if pending.completed_at:
            return Response({'error': 'already_completed'}, status=409)
        if pending.expires_at <= timezone.now():
            return Response({'error': 'token_expired'}, status=410)
        return Response({'status': 'valid', 'email': pending.email, 'first_name': pending.first_name,
                         'last_name': pending.last_name, 'expires_at': pending.expires_at,
                         'browser_locale': pending.browser_session.locale if pending.browser_session else None})


class OnboardingCompleteView(ApiView):
    """POST onboarding/complete/: use the token once, create the account, return tokens."""

    def post(self, request):
        token, country, dob = validate_completion(body_of(request))
        pending = PendingRegistration.objects.select_related('browser_session').filter(
            token_hash=sha256_hex(token)).first()
        if pending is None:
            return Response({'error': 'invalid_token'}, status=404)
        if pending.completed_at:
            return Response({'error': 'already_completed'}, status=409)
        if pending.expires_at <= timezone.now():
            return Response({'error': 'token_expired'}, status=410)
        # Checked before the insert so an older password account with this address is a clean 409.
        if (User.objects.filter(clerk_user_id=pending.clerk_user_id).exists()
                or User.objects.filter(email=pending.email).exists()):
            return Response({'error': 'already_registered'}, status=409)
        try:
            with transaction.atomic():
                # Compare-and-swap: this conditional UPDATE is the real guard against a double submit.
                consumed = PendingRegistration.objects.filter(pk=pending.pk, completed_at__isnull=True).update(
                    completed_at=timezone.now())
                if consumed != 1:
                    user = None
                else:
                    # No password: Clerk stays the only credential authority.
                    user = users.create_user({
                        'username': derive_username(pending), 'email': pending.email,
                        'first_name': pending.first_name, 'last_name': pending.last_name, 'country': country,
                        'date_of_birth': dob, 'clerk_user_id': pending.clerk_user_id}, None)
        except IntegrityError:
            # Two submissions of one link, or two Clerk users racing for one address.
            return Response({'error': 'already_registered'}, status=409)
        if user is None:
            return Response({'error': 'already_completed'}, status=409)
        emails.send_welcome_email(user)
        pair = tokens.issue_token_pair(user.id)
        session = pending.browser_session
        return Response({
            'refresh': pair['refresh'], 'access': pair['access'], 'user': user.profile(),
            # Public id only: the player must still approve the game request explicitly.
            'browser_session_id': str(session.session_id) if session else None,
            'browser_locale': session.locale if session else None,
        })
