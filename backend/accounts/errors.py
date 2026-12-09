"""Error types and response shapes shared by every view.

The website and the game read these bodies: `{detail}` for authentication and generic errors,
`{error}` for the codes the views return, and `{field: [messages]}` for validation. They are the
shapes Django REST Framework produced, so no client changed when the backend moved.
"""
import logging

from django.core.exceptions import RequestDataTooBig
from rest_framework.response import Response
from rest_framework.views import exception_handler as drf_exception_handler

logger = logging.getLogger(__name__)

#: DRF's stock validation messages, word for word (the website shows them).
MESSAGES = {
    'required': 'This field is required.',
    'blank': 'This field may not be blank.',
    'null': 'This field may not be null.',
    'not_string': 'Not a valid string.',
    'email': 'Enter a valid email address.',
    'username_invalid': ('Enter a valid username. This value may contain only letters, numbers, '
                         'and @/./+/-/_ characters.'),
    'username_taken': 'A user with that username already exists.',
    'email_taken': 'user with this email already exists.',
    'date_invalid': 'Date has wrong format. Use one of these formats instead: YYYY-MM-DD.',
    'boolean_invalid': 'Must be a valid boolean.',
}


def max_length_message(limit):
    """DRF's too-long message for a field limited to `limit` characters."""
    return f'Ensure this field has no more than {limit} characters.'


class ApiError(Exception):
    """An error that becomes an HTTP response with a fixed JSON body and optional headers."""

    def __init__(self, status, body, headers=None):
        super().__init__(body.get('detail') if isinstance(body, dict) else str(body))
        self.status = status
        self.body = body
        self.headers = headers or {}


def auth_failed(body, route_has_auth=True):
    """DRF's authentication failure: 401 with `WWW-Authenticate` on routes that authenticate,
    403 on routes with no authentication classes (there is no scheme to name)."""
    if route_has_auth:
        return ApiError(401, body, {'WWW-Authenticate': 'Bearer realm="api"'})
    return ApiError(403, body)


class FieldErrors:
    """Collects field errors in DRF's `{field: [message, ...]}` shape."""

    def __init__(self):
        self.errors = {}

    def add(self, field, message):
        """Record one message for `field`."""
        self.errors.setdefault(field, []).append(message)

    def raise_if_any(self):
        """Raise a 400 carrying every recorded error, if there are any."""
        if self.errors:
            raise ApiError(400, self.errors)


def exception_handler(exc, context):
    """DRF exception handler: `ApiError` keeps its body, oversized bodies become 413, DRF's own
    exceptions keep DRF's shape, and anything else is logged (without request data, which can hold
    passwords) and answered with a JSON 500."""
    if isinstance(exc, ApiError):
        response = Response(exc.body, status=exc.status)
        for name, value in exc.headers.items():
            response[name] = value
        return response
    if isinstance(exc, RequestDataTooBig):
        return Response({'detail': 'Request body is too large.'}, status=413)
    response = drf_exception_handler(exc, context)
    if response is not None:
        return response
    request = context.get('request')
    logger.error('Unhandled error on %s %s', getattr(request, 'method', '?'),
                 getattr(request, 'path', '?'), exc_info=exc)
    return Response({'detail': 'A server error occurred.'}, status=500)
