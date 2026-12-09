"""`python manage.py cleanup`: one pass of the hourly housekeeping."""
from django.core.management.base import BaseCommand

from accounts import account_deletion, tokens


class Command(BaseCommand):
    """Delete expired rows and retry queued Clerk deletions once."""

    help = 'Delete expired tokens, codes and browser requests, and retry queued Clerk deletions.'

    def handle(self, *args, **options):
        removed = tokens.purge_expired()
        self.stdout.write(f"Cleanup removed {removed['refresh_tokens']} refresh token(s), {removed['codes']} "
                          f"code(s), {removed['browser_sessions']} browser request(s)")
        clerk = account_deletion.process_clerk_deletions()
        self.stdout.write(f"Clerk deletions: {clerk['deleted']} done, {clerk['failed']} to retry")
        if clerk['stuck']:
            self.stderr.write(f"{clerk['stuck']} Clerk deletion(s) failed for 14 days; see accounts_clerkdeletion.")
