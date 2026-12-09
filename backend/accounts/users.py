"""User lookups, creation and field validation.

Validation messages copy Django REST Framework's word for word, because the website shows them.
"""
import re

from django.db import IntegrityError, transaction

from . import passwords
from .errors import ApiError, FieldErrors, MESSAGES, max_length_message
from .models import User

# Django's UnicodeUsernameValidator: letters, digits and @ . + - _ (Python's \w is Unicode-aware).
USERNAME_RE = re.compile(r'[\w.@+-]+')
# Close to Django's EmailValidator for real addresses: one @, no spaces, a dotted domain.
EMAIL_RE = re.compile(r'[^\s@]+@[^\s@]+\.[^\s@]+')

_UNSET = object()


def normalize_email(email):
    """Django's `normalize_email`: lower-case the domain part only."""
    return User.objects.normalize_email(email)


def create_user(fields, password):
    """Insert a user. `password` None stores an unusable password (Clerk-owned accounts).

    Does not send the welcome email; callers do that after their transaction commits."""
    user = User(
        username=User.normalize_username(fields['username']), email=normalize_email(fields.get('email') or ''),
        first_name=fields.get('first_name') or '', last_name=fields.get('last_name') or '',
        profile_picture=fields.get('profile_picture') or '', is_2fa_enabled=fields.get('is_2fa_enabled', False),
        country=fields.get('country'), phone_number=fields.get('phone_number'),
        clerk_user_id=fields.get('clerk_user_id'), date_of_birth=fields.get('date_of_birth'))
    user.password = passwords.make(password)
    user.save()
    return user


def conflict_field(error):
    """Which unique column (`email` or `username`) an `IntegrityError` violated."""
    constraint = getattr(getattr(error.__cause__, 'diag', None), 'constraint_name', '') or str(error)
    return 'email' if 'email' in constraint else 'username'


def conflict_error(error):
    """The 400 for a duplicate username or email that slipped past the pre-check (a parallel
    request took it)."""
    field = conflict_field(error)
    return ApiError(400, {field: [MESSAGES['email_taken'] if field == 'email' else MESSAGES['username_taken']]})


def read_string(errors, name, value=_UNSET, *, required=False, allow_blank=False, allow_null=False,
                max_length=None, trim=True):
    """Read one string field the way DRF's CharField does: numbers become text, other non-strings
    are refused, and surrounding whitespace is trimmed.

    Returns None when the value is absent and not required, or when it is invalid (an error is
    recorded); returns None for an allowed null."""
    if value is _UNSET:
        if required:
            errors.add(name, MESSAGES['required'])
        return None
    if value is None:
        if not allow_null:
            errors.add(name, MESSAGES['null'])
        return None
    if isinstance(value, bool) or not isinstance(value, (str, int, float)):
        errors.add(name, MESSAGES['not_string'])
        return None
    text = str(value)
    if trim:
        text = text.strip()
    if text == '' and not allow_blank:
        errors.add(name, MESSAGES['blank'])
        return None
    if max_length is not None and len(text) > max_length:
        errors.add(name, max_length_message(max_length))
        return None
    return text


def _check_username(errors, username, except_id):
    """Check a username's characters and that no other account holds it."""
    if username is None:
        return
    if not USERNAME_RE.fullmatch(username):
        errors.add('username', MESSAGES['username_invalid'])
        return
    taken = User.objects.filter(username=User.normalize_username(username))
    if except_id is not None:
        taken = taken.exclude(pk=except_id)
    if taken.exists():
        errors.add('username', MESSAGES['username_taken'])


def _check_email(errors, email, except_id):
    """Check an email's shape and that no other account holds it."""
    if email is None:
        return
    if not EMAIL_RE.fullmatch(email):
        errors.add('email', MESSAGES['email'])
        return
    taken = User.objects.filter(email=normalize_email(email))
    if except_id is not None:
        taken = taken.exclude(pk=except_id)
    if taken.exists():
        errors.add('email', MESSAGES['email_taken'])


def validate_registration(body):
    """Validate a registration body; raises 400 with field errors.

    The password is not trimmed, so it matches exactly what login later checks. Returns a dict of
    username, email, password, first_name, last_name, profile_picture and country."""
    errors = FieldErrors()
    get = body.get
    fields = {
        'username': read_string(errors, 'username', get('username', _UNSET), required=True, max_length=150),
        'email': read_string(errors, 'email', get('email', _UNSET), required=True, max_length=254),
        'password': read_string(errors, 'password', get('password', _UNSET), required=True, max_length=128, trim=False),
        'first_name': read_string(errors, 'first_name', get('first_name', _UNSET), allow_blank=True, max_length=150) or '',
        'last_name': read_string(errors, 'last_name', get('last_name', _UNSET), allow_blank=True, max_length=150) or '',
        'profile_picture': read_string(errors, 'profile_picture', get('profile_picture', _UNSET), allow_blank=True) or '',
        'country': read_string(errors, 'country', get('country', _UNSET), required=True, max_length=100),
    }
    _check_username(errors, fields['username'], None)
    _check_email(errors, fields['email'], None)
    errors.raise_if_any()
    return fields


def parse_boolean(value):
    """DRF BooleanField parsing: true/false, "true"/"false", 1/0 and similar; None if invalid."""
    if value is True or value == 1 and not isinstance(value, str) or value in ('true', 'True', '1', 'on', 'yes'):
        return True
    if value is False or value == 0 and not isinstance(value, str) or value in ('false', 'False', '0', 'off', 'no'):
        return False
    return None


def validate_profile_update(user, body, partial):
    """Validate a profile edit (PUT or PATCH); raises 400. Returns only the columns to change.

    `is_2fa_enabled` may be sent back unchanged; changing it here is a 400, because turning 2FA on
    or off needs an emailed code. A changed `email` is returned in the changes; the view then
    requires `email_code` (2026-11-15 EGM review, issue 5)."""
    errors = FieldErrors()
    changes = {}
    get = body.get
    specs = (('username', dict(required=not partial, max_length=150)),
             ('email', dict(required=not partial, max_length=254)),
             ('first_name', dict(allow_blank=True, max_length=150)),
             ('last_name', dict(allow_blank=True, max_length=150)),
             ('profile_picture', dict(allow_blank=True)),
             ('phone_number', dict(allow_blank=True, allow_null=True, max_length=20)),
             ('country', dict(allow_blank=True, allow_null=True, max_length=100)))
    for name, rules in specs:
        raw = get(name, _UNSET)
        value = read_string(errors, name, raw, **rules)
        # A null that is allowed is a real change (clears the column); an absent field is not.
        if value is not None or (raw is None and rules.get('allow_null')):
            changes[name] = value
    if 'is_2fa_enabled' in body:
        wanted = parse_boolean(body['is_2fa_enabled'])
        if wanted is None:
            errors.add('is_2fa_enabled', MESSAGES['boolean_invalid'])
        elif wanted and not user.is_2fa_enabled:
            errors.add('is_2fa_enabled', 'Use the emailed code (/api/auth/2fa/enable/) to turn on two-factor sign-in.')
        elif not wanted and user.is_2fa_enabled:
            errors.add('is_2fa_enabled', 'Use the emailed code (/api/auth/2fa/disable-request/) to turn off two-factor sign-in.')
    _check_username(errors, changes.get('username'), user.pk)
    _check_email(errors, changes.get('email'), user.pk)
    errors.raise_if_any()
    if 'username' in changes:
        changes['username'] = User.normalize_username(changes['username'])
    if 'email' in changes:
        changes['email'] = normalize_email(changes['email'])
        # The account page always sends the email; an unchanged one is not a change (no code needed).
        if changes['email'] == user.email:
            del changes['email']
    return changes


def update_user(user, changes):
    """Apply validated profile changes and return the updated user."""
    if not changes:
        return user
    for name, value in changes.items():
        setattr(user, name, value)
    try:
        with transaction.atomic():
            user.save(update_fields=list(changes))
    except IntegrityError as error:
        # A parallel edit took the name or address between the check and this update.
        raise conflict_error(error) from error
    return user
