"""The emails the API sends, with the text and HTML of the earlier versions: the welcome mail, the
2FA code mails, the onboarding link, and plain security notices.

Every user-supplied value placed in HTML is escaped. Messages are Django `EmailMultiAlternatives`
objects, sent through whichever `EMAIL_BACKEND` is configured.
"""
import html
import logging

from django.conf import settings
from django.core.mail import EmailMultiAlternatives

logger = logging.getLogger(__name__)

# Colour is declared on .terminal as well as on body, and inline on paragraphs: mail clients often
# move the message into their own container, where the `body` rule stops matching.
TERMINAL_STYLE = """
            body { background-color: #05070a; color: #e2e8f0; font-family: 'Courier New', Courier, monospace; margin: 0; padding: 20px; }
            .terminal { max-width: 600px; margin: 0 auto; background-color: #0b0e14; color: #e2e8f0; border: 2px solid #00f3ff; box-shadow: 0 0 20px rgba(0, 243, 255, 0.2); padding: 30px; border-radius: 4px; }
            .header { border-bottom: 2px solid #ff007f; padding-bottom: 15px; margin-bottom: 25px; text-align: center; }
            .header h1 { color: #00f3ff; font-size: 24px; margin: 0; text-transform: uppercase; letter-spacing: 3px; text-shadow: 0 0 10px rgba(0, 243, 255, 0.5); }
            .greeting { font-size: 18px; color: #ff007f; margin-bottom: 20px; font-weight: bold; text-shadow: 0 0 5px rgba(255, 0, 127, 0.3); }
            .details { background-color: #030508; color: #e2e8f0; border-left: 3px solid #ff007f; padding: 15px; margin: 20px 0; font-size: 14px; line-height: 1.6; }
            .status-active { color: #39ff14; font-weight: bold; text-shadow: 0 0 5px rgba(57, 255, 20, 0.5); }
            .cta { display: inline-block; margin: 10px 0 20px; padding: 14px 28px; background-color: #00f3ff; color: #05070a; font-weight: bold; text-transform: uppercase; letter-spacing: 2px; text-decoration: none; border-radius: 3px; }
            .footer { margin-top: 30px; font-size: 11px; color: #94a3b8; text-align: center; border-top: 1px solid #1a202c; padding-top: 15px; }"""


def esc(value):
    """Escape text for HTML."""
    return html.escape(str(value), quote=True)


def _page(inner):
    """Wrap a terminal-styled body in the shared HTML page."""
    return f"""<!DOCTYPE html>
<html>
<head>
    <meta charset="utf-8">
    <meta name="color-scheme" content="dark light">
    <meta name="supported-color-schemes" content="dark light">
    <style>{TERMINAL_STYLE}
    </style>
</head>
<body>
    <div class="terminal">
        <div class="header">
            <h1>[ AXIOM_FORCE_MAIN_NET ]</h1>
        </div>
{inner}
        <div class="footer">
            AXIOM FORCE TERMINAL DIRECTIVE // CONFIDENTIAL TRANSMISSION // DO NOT REPLICATE
        </div>
    </div>
</body>
</html>"""


def _message(subject, text, to, html_body=None):
    """Build a message from the configured sender."""
    message = EmailMultiAlternatives(subject, text, settings.DEFAULT_FROM_EMAIL, [to])
    if html_body is not None:
        message.attach_alternative(html_body, 'text/html')
    return message


def welcome_email(user):
    """The welcome mail sent once when an account is created; None when the user has no address."""
    if not user.email:
        return None
    text = ('=== AXIOM FORCE TERMINAL SIGN-IN SUCCESSFUL ===\n\n'
            f'Welcome to the mainframe, Operator {user.username}.\n\n'
            'Your user profile has been successfully initialized. You have been granted access '
            'to the Frog Jumper simulation network.\n\n'
            'STATUS: ACTIVE\nIP PROTOCOL: DETECTED\nLEVEL ACCESS: LEVEL 1 OPERATOR\n\n'
            'Prepare for deployment. See you on the leaderboard.\n\n'
            '----------------------------------------\nAxiom Force Terminal Admin\n')
    body = _page(f"""        <div class="greeting">
            &gt; CONNECTION ESTABLISHED: OPERATOR_{esc(user.username.upper())}
        </div>
        <p style="color: #e2e8f0;">Welcome to the simulation grid. Your system profile has been successfully integrated into the Frog Jumper network.</p>
        <div class="details">
            <strong>SYSTEM STATUS REPORT:</strong><br>
            ------------------------------<br>
            ACCESS LEVEL : OPERATOR (LVL_1)<br>
            SESSION CODE : SECURE<br>
            GRID STATUS  : <span class="status-active">ONLINE</span>
        </div>
        <p style="color: #e2e8f0;">Prepare your reflexes. Jump, survive, and dominate the ranking boards.</p>""")
    return _message(f'SYS_INIT: Welcome to Frog Jumper, {user.username}', text, user.email, body)


def send_welcome_email(user):
    """Send the welcome mail, logging (never raising) on failure: a mail outage must not fail
    registration."""
    message = welcome_email(user)
    if message is None:
        return
    try:
        message.send(fail_silently=False)
    except Exception:
        logger.exception('Error sending welcome email to %s', user.email)


def send_security_notice(to, kind, new_email=''):
    """A plain notice to the account's (old) address after a security-relevant change, so the owner
    learns about it even if someone else made it. `kind` is `2fa_off`, `email_changed` or
    `account_deleted`. Failures are logged, never raised."""
    if not to:
        return
    if kind == '2fa_off':
        subject = 'Frog Jumper 2FA Was Turned Off'
        text = ('Two-Factor Authentication was turned off on your account, and other signed-in sessions were '
                "signed out.\n\nIf this wasn't you, sign in, turn it back on and change your password.")
    elif kind == 'account_deleted':
        subject = 'Your Frog Jumper Account Was Deleted'
        text = ('Your account, profile, sign-in identity, security settings and game saves have been deleted, '
                'and every signed-in session was signed out. This cannot be undone.\n\nYou can create a new '
                "account at any time.\n\nIf this wasn't you, contact support at once.")
    else:
        subject = 'Frog Jumper Email Address Changed'
        text = (f'The email address on your account was changed to {new_email}, and other signed-in sessions '
                "were signed out.\n\nIf this wasn't you, contact support at once.")
    try:
        _message(subject, text, to).send(fail_silently=False)
    except Exception:
        logger.exception('Error sending security notice to %s', to)


_CODE_MAILS = {
    'opt_in': ('Verify Your Frog Jumper 2FA Setup',
               'Welcome to a more secure Frog Jumper experience!\n\nYour verification code to enable '
               'Two-Factor Authentication is: {code}\n\nThis code will expire in 10 minutes.'),
    'login': ('Your Frog Jumper Login Code',
              "A login attempt was made on your account. Your verification code is: {code}\n\nThis code will "
              "expire in 10 minutes. If this wasn't you, please secure your account."),
    'opt_out': ('Confirm Turning Off Frog Jumper 2FA',
                'Someone asked to turn off Two-Factor Authentication on your account. Your verification code '
                "is: {code}\n\nThis code will expire in 10 minutes. If this wasn't you, do not share it, and "
                'change your password.'),
    'delete_account': ('Confirm Deleting Your Frog Jumper Account',
                       'Someone asked to permanently delete your account. Your verification code is: {code}\n\n'
                       'This code will expire in 10 minutes. Deleting removes your account, profile, sign-in '
                       "identity, security settings and game saves; it cannot be undone.\n\nIf this wasn't you, "
                       'do not share the code, and change your password.'),
    'email_change': ('Confirm Your Frog Jumper Email Change',
                     'Someone asked to change the email address on your account. Your verification code is: '
                     "{code}\n\nThis code will expire in 10 minutes. If this wasn't you, do not share it, and "
                     'change your password.'),
}


def two_factor_email(user, code, purpose):
    """The 2FA code mail for `purpose` (`opt_in`, `login`, `opt_out`, `email_change`,
    `delete_account`)."""
    subject, template = _CODE_MAILS.get(purpose, ('Frog Jumper Security Code', 'Your security code is: {code}'))
    return _message(subject, template.format(code=code), user.email)


def onboarding_email(to, raw_token, first_name):
    """The onboarding link mail. The link is deliberately not locale-prefixed: the website's
    catch-all locale route drops the query string, which would lose `?token=`."""
    link = f"{settings.FRONTEND_URL.rstrip('/')}/onboarding?token={raw_token}"
    ttl = settings.ONBOARDING_TOKEN_TTL_HOURS
    greeting = (first_name or '').strip() or 'Operator'
    text = ('=== AXIOM FORCE // REGISTRATION INCOMPLETE ===\n\n'
            f'Welcome, {greeting}.\n\n'
            'Your identity has been verified, but your operator profile is not yet '
            'on the grid. Two fields remain before your account is created:\n\n'
            '  [1] COUNTRY OF OPERATION\n  [2] DATE OF BIRTH\n\n'
            f'Complete them here:\n\n{link}\n\n'
            f'This link expires in {ttl} hours and can only be used once.\n'
            'If you did not register for Frog Jumper, ignore this message -- no '
            'account will be created.\n\n'
            '----------------------------------------\nAxiom Force Terminal Admin\n')
    body = _page(f"""        <div class="greeting">
            &gt; IDENTITY VERIFIED: {esc(greeting.upper())}
        </div>
        <p style="color: #e2e8f0;">Your credentials cleared the gate, but your operator profile is not on the grid yet. Two required fields remain before your account is created.</p>
        <div class="details">
            <strong>OUTSTANDING FIELDS:</strong><br>
            ------------------------------<br>
            [1] COUNTRY OF OPERATION<br>
            [2] DATE OF BIRTH<br>
            ------------------------------<br>
            LINK EXPIRY : {ttl} HOURS<br>
            USES        : 1
        </div>
        <p style="color: #e2e8f0;">Resume registration:</p>
        <a class="cta" href="{esc(link)}">Finish Setup</a>
        <p style="font-size: 11px; color: #67e8f9; word-break: break-all;">{esc(link)}</p>
        <p style="font-size: 12px; color: #94a3b8;">If you did not register for Frog Jumper, ignore this message &mdash; no account will be created.</p>""")
    return _message('SYS_INIT: Complete your Axiom Force registration', text, to, body)
