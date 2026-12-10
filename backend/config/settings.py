"""Settings for the Axiom Force accounts API (Django 6 + Django REST Framework).

Everything is read from environment variables with the same names the Express version used, so
an existing `.env` keeps working. The token signing key has no fallback: `JWT_SIGNING_KEY` must be
set to at least 32 characters (the test runner supplies a throwaway one).

Nothing in this module touches the network or the database.
"""
import os
import sys
from pathlib import Path

from django.core.exceptions import ImproperlyConfigured

BASE_DIR = Path(__file__).resolve().parent.parent


def env_int(name, default):
    """Read an integer environment variable, falling back when it is missing or not a number."""
    try:
        return int(os.environ.get(name, ''))
    except ValueError:
        return default


def env_seconds(name, default):
    """Read a positive number of seconds (float), falling back to `default` otherwise."""
    try:
        value = float(os.environ.get(name, ''))
    except ValueError:
        return default
    return value if value > 0 else default


def env_list(name, default=''):
    """Read a comma-separated list, dropping blanks and surrounding spaces."""
    return [item.strip() for item in os.environ.get(name, default).split(',') if item.strip()]


TESTING = len(sys.argv) > 1 and sys.argv[1] == 'test'

# --- Token signing -----------------------------------------------------------------------------
JWT_SIGNING_KEY = os.environ.get('JWT_SIGNING_KEY', '')
if TESTING and not JWT_SIGNING_KEY:
    JWT_SIGNING_KEY = 'test-only-signing-key-0123456789abcdef-not-a-secret'
if len(JWT_SIGNING_KEY) < 32:
    raise ImproperlyConfigured(
        'JWT_SIGNING_KEY must be set to a random value of at least 32 characters (see .env.example).')
ACCESS_TOKEN_TTL_SECONDS = 60 * 60
REFRESH_TOKEN_TTL_SECONDS = 7 * 24 * 60 * 60
# Django 6's default PBKDF2 count. Verification reads the count stored in each hash, so hashes
# made at any count keep working.
PASSWORD_ITERATIONS = env_int('PASSWORD_ITERATIONS', 1_200_000)
MAX_CONCURRENT_HASHES = env_int('MAX_CONCURRENT_HASHES', 4)

SECRET_KEY = os.environ.get('DJANGO_SECRET_KEY') or JWT_SIGNING_KEY
DEBUG = os.environ.get('DJANGO_DEBUG', '') == '1'
# A JSON API behind the website's own host; there is no host-based routing to protect.
ALLOWED_HOSTS = ['*']

INSTALLED_APPS = [
    'django.contrib.contenttypes',
    'django.contrib.auth',
    'rest_framework',
    'accounts',
    'game',
]
# Epic sign-in exists only in the racing API, which copies this file (its `epic/` folder).
if (BASE_DIR / 'epic').is_dir():
    INSTALLED_APPS.append('epic')
#: The Epic client id that ID tokens must be issued to; empty refuses every Epic token.
EPIC_CLIENT_ID = os.environ.get('EPIC_CLIENT_ID', '')
AUTH_USER_MODEL = 'accounts.User'

MIDDLEWARE = [
    'accounts.middleware.CorsMiddleware',
]
ROOT_URLCONF = 'config.urls'
WSGI_APPLICATION = 'config.wsgi.application'
# Routes accept both `/x/` and `/x` (the patterns say so); no redirect is wanted.
APPEND_SLASH = False
# Django's default upload limit, 2.5 MB: profile pictures arrive as base64 text.
DATA_UPLOAD_MAX_MEMORY_SIZE = 2_621_440
USE_TZ = True
TIME_ZONE = 'UTC'
DEFAULT_AUTO_FIELD = 'django.db.models.BigAutoField'

DATABASES = {
    'default': {
        'ENGINE': 'django.db.backends.postgresql',
        'HOST': os.environ.get('DB_HOST', '127.0.0.1'),
        'PORT': os.environ.get('DB_PORT', '5432'),
        'NAME': os.environ.get('DB_NAME', 'accounts_db'),
        'USER': os.environ.get('DB_USER', 'postgres'),
        'PASSWORD': os.environ.get('DB_PASSWORD', 'postgres'),
    }
}

REST_FRAMEWORK = {
    'DEFAULT_AUTHENTICATION_CLASSES': [],
    'DEFAULT_PERMISSION_CLASSES': [],
    'DEFAULT_RENDERER_CLASSES': ['rest_framework.renderers.JSONRenderer'],
    'DEFAULT_PARSER_CLASSES': [
        'rest_framework.parsers.JSONParser',
        'rest_framework.parsers.FormParser',
    ],
    'EXCEPTION_HANDLER': 'accounts.errors.exception_handler',
    # Anonymous requests have `request.user = None`; the views check for that themselves.
    'UNAUTHENTICATED_USER': None,
    'UNAUTHENTICATED_TOKEN': None,
}

# --- Website, mail and Clerk -------------------------------------------------------------------
PORT = env_int('PORT', 8000)
FRONTEND_URL = os.environ.get('FRONTEND_URL', 'http://localhost:5173')
RESEND_API_KEY = os.environ.get('RESEND_API_KEY', '')
DEFAULT_FROM_EMAIL = os.environ.get('DEFAULT_FROM_EMAIL', 'Axiom Force <onboarding@resend.dev>')
RESEND_TIMEOUT = env_seconds('RESEND_TIMEOUT', 10)
# Resend when a key is set; otherwise the message is printed (tests use Django's locmem backend).
EMAIL_BACKEND = ('accounts.mail.ResendEmailBackend' if RESEND_API_KEY
                 else 'django.core.mail.backends.console.EmailBackend')

CLERK_SECRET_KEY = os.environ.get('CLERK_SECRET_KEY', '')
CLERK_ISSUER = os.environ.get('CLERK_ISSUER', '').rstrip('/')
CLERK_JWKS_URL = os.environ.get('CLERK_JWKS_URL', f'{CLERK_ISSUER}/.well-known/jwks.json')
CLERK_AUTHORIZED_PARTIES = env_list('CLERK_AUTHORIZED_PARTIES', 'http://localhost:5173')
CLERK_API_BASE = os.environ.get('CLERK_API_BASE', 'https://api.clerk.com/v1')
CLERK_TIMEOUT = env_seconds('CLERK_TIMEOUT', 10)

ONBOARDING_TOKEN_TTL_HOURS = env_int('ONBOARDING_TOKEN_TTL_HOURS', 24)
ONBOARDING_RESEND_COOLDOWN = env_int('ONBOARDING_RESEND_COOLDOWN', 60)
ONBOARDING_MAX_SENDS = env_int('ONBOARDING_MAX_SENDS', 5)
ONBOARDING_IP_HOURLY_LIMIT = env_int('ONBOARDING_IP_HOURLY_LIMIT', 5)
ONBOARDING_GLOBAL_HOURLY_LIMIT = env_int('ONBOARDING_GLOBAL_HOURLY_LIMIT', 100)

# --- Rate limits (2026-11-15 EGM review, issue 1; 2026-11-18 for game writes) ------------------
BROWSER_THROTTLE_PER_MINUTE = env_int('BROWSER_THROTTLE_PER_MINUTE', 90)
AUTH_PER_IP_PER_MINUTE = env_int('AUTH_PER_IP_PER_MINUTE', 10)
LOGIN_PER_USER_PER_15_MIN = env_int('LOGIN_PER_USER_PER_15_MIN', 10)
CODES_PER_USER_PER_15_MIN = env_int('CODES_PER_USER_PER_15_MIN', 5)
# World autosave runs every 20 s plus action commits; 120 a minute leaves wide headroom.
GAME_WRITES_PER_USER_PER_MINUTE = env_int('GAME_WRITES_PER_USER_PER_MINUTE', 120)
LEADERBOARD_PER_IP_PER_MINUTE = env_int('LEADERBOARD_PER_IP_PER_MINUTE', 30)
TWO_FACTOR_MAX_ATTEMPTS = 5
# Only a request from this reverse proxy may set X-Forwarded-For. Empty means no host is trusted.
TRUSTED_PROXY_HOST = os.environ.get('TRUSTED_PROXY_HOST', '')
TRUSTED_PROXY_ADDRESSES = env_list('TRUSTED_PROXY_ADDRESSES')

# Built website served by Django when present (see config/urls.py); empty disables it.
WEBSITE_DIST = os.environ.get('WEBSITE_DIST', str(BASE_DIR.parent.parent.parent / 'axiom_force_website' / 'dist'))

LOGGING = {
    'version': 1,
    'disable_existing_loggers': False,
    'handlers': {'console': {'class': 'logging.StreamHandler'}},
    'root': {'handlers': ['console'], 'level': 'INFO'},
}
