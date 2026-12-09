"""`python manage.py serve`: start the racing API.

Waits for PostgreSQL, applies migrations (`--fake-initial`, so a database first made by the
Express or older Django version is adopted, not recreated), starts the hourly cleanup thread and
serves the ASGI app (HTTP API plus the `/ws/race` WebSocket relay) with uvicorn on `PORT` (default 8000).
"""
import logging
import threading
import time

from django.conf import settings
from django.core.management import call_command
from django.core.management.base import BaseCommand
from django.db import OperationalError, connection

from accounts import account_deletion, tokens

logger = logging.getLogger(__name__)


def cleanup_loop(interval_seconds=3600):
    """Run the cleanup now and then every `interval_seconds`, logging (never raising) errors."""
    while True:
        try:
            removed = tokens.purge_expired()
            if any(removed.values()):
                logger.info('Cleanup removed %s', removed)
        except Exception:
            logger.exception('Cleanup failed')
        try:
            clerk = account_deletion.process_clerk_deletions()
            if clerk['deleted'] or clerk['failed']:
                logger.info('Clerk deletions: %(deleted)s done, %(failed)s to retry', clerk)
            if clerk['stuck']:
                logger.warning('%s Clerk deletion(s) failed for 14 days; see accounts_clerkdeletion.', clerk['stuck'])
        except Exception:
            logger.exception('Clerk deletion retry failed')
        time.sleep(interval_seconds)


class Command(BaseCommand):
    """Serve the API with uvicorn."""

    help = 'Apply migrations and serve the racing API.'

    def add_arguments(self, parser):
        parser.add_argument('--port', type=int, default=settings.PORT)
        parser.add_argument('--host', default='0.0.0.0')

    def handle(self, *args, **options):
        import uvicorn

        for attempt in range(30):  # PostgreSQL may still be starting
            try:
                connection.ensure_connection()
                break
            except OperationalError as error:
                if attempt == 29:
                    raise
                self.stderr.write(f'Waiting for PostgreSQL ({str(error).strip().splitlines()[0]})')
                time.sleep(2)
        call_command('migrate', fake_initial=True, interactive=False, verbosity=0)
        threading.Thread(target=cleanup_loop, daemon=True, name='cleanup').start()
        self.stdout.write(f"Axiom Force racing API listening on port {options['port']}")
        uvicorn.run('config.asgi:application', host=options['host'], port=options['port'], log_level='info')
