"""Settings for the throwaway browser-test API (`manage.py e2e_server --settings=config.e2e_settings`).

Same as the real settings except: the database is the disposable `test_browser_handoff`, mail is
kept in memory, the per-IP auth limit is lifted (lifecycle cases share the runner's address; rate
limits have their own tests), and the URLs add the test-only `/__test__/` routes.
"""
from .settings import *  # noqa: F401,F403
from .settings import DATABASES as _REAL_DATABASES

E2E_DATABASE = 'test_browser_handoff'
DATABASES = {'default': {**_REAL_DATABASES['default'], 'NAME': E2E_DATABASE}}
ROOT_URLCONF = 'config.e2e_urls'
EMAIL_BACKEND = 'django.core.mail.backends.locmem.EmailBackend'
AUTH_PER_IP_PER_MINUTE = 1000
