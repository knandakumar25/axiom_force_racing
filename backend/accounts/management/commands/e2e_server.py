"""`python manage.py e2e_server --settings=config.e2e_settings`: throwaway API for the Playwright
browser sign-in test (see the website's `playwright/README.md`).

It recreates its own database, `test_browser_handoff` (never `accounts_db`), applies the
migrations, keeps every outgoing email in memory, and serves the real API on port 8002 with the
test-only `/__test__/` routes (`config/e2e_urls.py`). It refuses to start without a Clerk
development key (`sk_test_...`) and refuses to run against any other database. Ctrl-C and
`POST /__test__/stop` drop the database.
"""
import psycopg
from django.conf import settings
from django.core.management import call_command
from django.core.management.base import BaseCommand, CommandError
from psycopg import sql

TEST_DB = 'test_browser_handoff'


def _admin_connection():
    """A connection to the `postgres` maintenance database with the configured credentials."""
    db = settings.DATABASES['default']
    return psycopg.connect(host=db['HOST'], port=db['PORT'], user=db['USER'], password=db['PASSWORD'],
                           dbname='postgres', autocommit=True)


def reset_database(recreate):
    """Force-drop the throwaway database and optionally recreate it."""
    if settings.DATABASES['default']['NAME'] != TEST_DB:
        raise CommandError(f'Refusing to touch any database but {TEST_DB}; use --settings=config.e2e_settings.')
    from django.db import connections
    connections.close_all()
    with _admin_connection() as admin:
        admin.execute(sql.SQL('DROP DATABASE IF EXISTS {} WITH (FORCE)').format(sql.Identifier(TEST_DB)))
        if recreate:
            admin.execute(sql.SQL('CREATE DATABASE {}').format(sql.Identifier(TEST_DB)))


def drop_database():
    """Remove the throwaway database (called on stop)."""
    reset_database(False)


class Command(BaseCommand):
    """Serve the isolated browser-test API on port 8002."""

    help = 'Serve a throwaway API with test-only routes for the browser sign-in test.'

    def handle(self, *args, **options):
        from waitress import serve
        from config.wsgi import application

        if not settings.CLERK_SECRET_KEY.startswith('sk_test_'):
            raise CommandError('A Clerk development instance (sk_test_ key) is required')
        reset_database(True)
        call_command('migrate', interactive=False, verbosity=0)
        self.stdout.write('Isolated browser test backend ready')
        try:
            serve(application, host='0.0.0.0', port=8002, threads=8)
        finally:
            drop_database()
            self.stdout.write('Isolated browser test database removed')
