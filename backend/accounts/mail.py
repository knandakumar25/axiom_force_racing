"""Outgoing mail through the Resend HTTP API, as a Django email backend.

`settings.EMAIL_BACKEND` selects it when `RESEND_API_KEY` is set; otherwise Django's console
backend prints messages, and tests use Django's `locmem` backend (`django.core.mail.outbox`).
"""
import base64
import json
import logging

from django.conf import settings
from django.core.mail.backends.base import BaseEmailBackend

from . import http

logger = logging.getLogger(__name__)
RESEND_API_URL = 'https://api.resend.com/emails'


class ResendAPIError(Exception):
    """Resend refused the message or could not be reached."""


class MailConfigError(Exception):
    """Sending was attempted with no API key."""


def resend_payload(message):
    """Map a Django `EmailMessage` onto Resend's JSON body. Empty lists are left out (Resend
    rejects `[]`), and a `From` header overrides `from_email`."""
    payload = {'from': message.extra_headers.get('From') or message.from_email,
               'to': list(message.to), 'subject': message.subject}
    for key, values in (('cc', message.cc), ('bcc', message.bcc), ('reply_to', message.reply_to)):
        if values:
            payload[key] = list(values)
    for content, mimetype in getattr(message, 'alternatives', []):
        if mimetype == 'text/html':
            payload['html'] = content
    if message.body:
        payload['text'] = message.body
    attachments = []
    for item in message.attachments:
        if isinstance(item, tuple):
            filename, content, mimetype = item
            raw = content.encode() if isinstance(content, str) else content
            attachments.append({'filename': filename, 'content': base64.b64encode(raw).decode(),
                                'content_type': mimetype})
    if attachments:
        payload['attachments'] = attachments
    return payload


class ResendEmailBackend(BaseEmailBackend):
    """Sends each message with one POST to Resend. With `fail_silently` an error is logged and
    the message counted as not sent; otherwise the first error is raised."""

    def __init__(self, fail_silently=False, api_key=None, **kwargs):
        super().__init__(fail_silently=fail_silently, **kwargs)
        # An explicitly passed empty key stays empty; it is never replaced from settings.
        self.api_key = settings.RESEND_API_KEY if api_key is None else api_key

    def send_messages(self, email_messages):
        """Send each message; returns how many Resend accepted."""
        sent = 0
        for message in email_messages or []:
            try:
                self._send_one(message)
                sent += 1
            except Exception:
                if not self.fail_silently:
                    raise
                logger.exception('Resend: failed to send %r', message.subject)
        return sent

    def _send_one(self, message):
        """POST one message; returns Resend's message id (None when the body is not JSON)."""
        if not self.api_key:
            raise MailConfigError('RESEND_API_KEY is not set, so the Resend mail backend cannot send. '
                                  'Set it in the environment (see .env.example).')
        try:
            status, body = http.request(
                RESEND_API_URL, 'POST',
                {'Authorization': f'Bearer {self.api_key}', 'Content-Type': 'application/json'},
                json.dumps(resend_payload(message)).encode(), settings.RESEND_TIMEOUT)
        except OSError as error:
            raise ResendAPIError(f'Could not reach Resend: {error}') from error
        if not 200 <= status < 300:
            # The body is the only clue about why Resend refused (unverified domain, bad key, ...).
            raise ResendAPIError(f'Resend rejected the message (HTTP {status}): {body}')
        try:
            message_id = json.loads(body).get('id') if body else None
        except (ValueError, AttributeError):
            message_id = None
        # Accepted is not delivered; the id is the handle for checking delivery in Resend.
        logger.info('Resend accepted %r for %s (id=%s)', message.subject, ', '.join(message.to), message_id)
        return message_id
