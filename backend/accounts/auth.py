"""Authentication classes matching DRF's JWTAuthentication behaviour.

Three kinds of route existed, and the website relies on the difference:

- signed-in only (`SignedInAuthentication` + `IsAuthenticated`): no token gives 401. Also accepts
  an explicit `Clerk <session token>` scheme, which restores website account access after a reload.
- anonymous allowed (`OptionalBearerAuthentication`): a bad or expired token still gives 401, and the
  website reacts to that by refreshing its token.
- routes with no authentication classes at all ignore the header (browser sign-in, onboarding,
  countries), so a stale website token never blocks them.
"""
import re

from rest_framework.authentication import BaseAuthentication

from . import clerk
from .errors import ApiError, auth_failed
from .models import User
from .tokens import user_id_from_access_token

_CLERK_SCHEME = re.compile(r'^Clerk(?:\s|$)', re.IGNORECASE)


def bearer_token(request, route_has_auth=True):
    """The raw token from the Authorization header, or None when there is no header or it uses
    another scheme (the request is then anonymous). Raises for "Bearer" with no token or with
    spaces in it, as DRF does."""
    header = request.META.get('HTTP_AUTHORIZATION', '')
    if not header:
        return None
    parts = header.strip().split()
    if not parts or parts[0] != 'Bearer':
        return None
    if len(parts) == 1:
        raise auth_failed({'detail': 'Invalid Authorization header. No credentials provided.'}, route_has_auth)
    if len(parts) > 2:
        raise auth_failed({'detail': 'Invalid Authorization header. Credentials string should not contain spaces.'},
                          route_has_auth)
    return parts[1]


def user_from_request(request, route_has_auth=True):
    """The user for the request's Bearer token, or None when no token was sent. `route_has_auth`
    False makes failures 403 (routes with no authentication classes)."""
    token = bearer_token(request, route_has_auth)
    if token is None:
        return None
    user_id = user_id_from_access_token(token, route_has_auth)
    user = User.objects.filter(pk=user_id).first()
    if user is None:
        raise auth_failed({'detail': 'User not found', 'code': 'user_not_found'}, route_has_auth)
    if not user.is_active:
        raise auth_failed({'detail': 'User is inactive', 'code': 'user_inactive'}, route_has_auth)
    return user


class _BearerBase(BaseAuthentication):
    """Names the scheme in 401 responses."""

    def authenticate_header(self, request):
        return 'Bearer realm="api"'


class OptionalBearerAuthentication(_BearerBase):
    """Bearer tokens only; anonymous is fine, a bad token is 401."""

    def authenticate(self, request):
        user = user_from_request(request)
        return (user, None) if user else None


class SignedInAuthentication(_BearerBase):
    """Bearer tokens, or `Clerk <token>` for the website after a reload. Leaves the request
    anonymous when no credentials are sent (the `IsAuthenticated` permission then answers 401)."""

    def authenticate(self, request):
        header = request.META.get('HTTP_AUTHORIZATION', '')
        if not _CLERK_SCHEME.match(header):
            user = user_from_request(request)
            return (user, None) if user else None
        parts = header.strip().split()
        if len(parts) != 2:
            raise auth_failed({'detail': 'Invalid Clerk session'})
        try:
            subject = clerk.clerk_subject(parts[1])
        except ApiError:
            raise auth_failed({'detail': 'Invalid Clerk session'}) from None
        if not clerk.is_valid_user_id(subject):
            raise auth_failed({'detail': 'Invalid Clerk session'})
        user = User.objects.filter(clerk_user_id=subject).first()
        if user is None:
            raise ApiError(403, {'error': 'onboarding_required'})
        if not user.is_active:
            raise auth_failed({'detail': 'User is inactive', 'code': 'user_inactive'})
        return (user, None)
