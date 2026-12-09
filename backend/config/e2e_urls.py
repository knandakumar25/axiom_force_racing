"""URLs for the throwaway browser-test API: the real API plus test-only routes the normal server
never has. These routes are not authenticated; they exist only under `config.e2e_settings`.

    GET  /__test__/ready         {ready: true}
    GET  /__test__/mail          captured messages as [{to, body}]
    POST /__test__/seed          {id, email, username}: create an onboarded account for a Clerk
                                 test user (only `+clerk_test@example.com` addresses are accepted)
    POST /__test__/expire-codes  {username, purpose}: age only browsercheck fixture codes
    POST /__test__/stop          answer, then drop the test database and exit
"""
import json
import os
import threading
from datetime import timedelta

from django.core import mail
from django.http import JsonResponse
from django.urls import include, path
from django.utils import timezone
from django.views.decorators.csrf import csrf_exempt
from django.views.decorators.http import require_GET, require_POST

from accounts import users
from accounts.models import TwoFactorCode, User


def _json(request):
    """The request body as a dict (empty when it is not a JSON object)."""
    try:
        data = json.loads(request.body or b'{}')
    except ValueError:
        return {}
    return data if isinstance(data, dict) else {}


def _reply(payload, status=200):
    """A JSON response that is never cached."""
    response = JsonResponse(payload, status=status)
    response['Cache-Control'] = 'no-store'
    return response


@require_GET
def ready(request):
    return _reply({'ready': True})


@require_GET
def captured_mail(request):
    return _reply([{'to': m.to, 'body': m.body} for m in getattr(mail, 'outbox', [])])


@csrf_exempt
@require_POST
def seed(request):
    data = _json(request)
    email = data.get('email')
    if not isinstance(email, str) or not email.endswith('@example.com') or '+clerk_test' not in email:
        return _reply({'error': 'Only disposable Clerk test addresses are allowed'}, 400)
    found = User.objects.filter(clerk_user_id=data.get('id')).first()
    user = found or users.create_user({'username': data.get('username'), 'email': email, 'country': 'Japan',
                                       'date_of_birth': '1995-04-12', 'clerk_user_id': data.get('id')}, None)
    return _reply({'username': user.username})


@csrf_exempt
@require_POST
def expire_codes(request):
    """Age only an isolated fixture's codes, without waiting ten minutes in browser checks."""
    data = _json(request)
    username, purpose = data.get('username'), data.get('purpose')
    if (not isinstance(username, str) or not username.startswith('browsercheck')
            or purpose not in ('opt_in', 'login', 'opt_out', 'email_change')):
        return _reply({'error': 'Only browsercheck fixture codes may be expired'}, 400)
    TwoFactorCode.objects.filter(user__username=username, purpose=purpose).update(
        created_at=timezone.now() - timedelta(minutes=11))
    return _reply({'expired': True})


@csrf_exempt
@require_POST
def stop(request):
    from accounts.management.commands.e2e_server import drop_database
    threading.Timer(0.2, lambda: (drop_database(), os._exit(0))).start()
    return _reply({'stopping': True})


urlpatterns = [
    path('__test__/ready', ready),
    path('__test__/mail', captured_mail),
    path('__test__/seed', seed),
    path('__test__/expire-codes', expire_codes),
    path('__test__/stop', stop),
    path('', include('config.urls')),
]
