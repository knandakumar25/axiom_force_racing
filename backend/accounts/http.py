"""One outgoing HTTP call, in one place, so tests can replace it and see the request."""
import urllib.error
import urllib.request

USER_AGENT = 'AxiomForce-Mailer/1.0'


def request(url, method='GET', headers=None, body=None, timeout=10):
    """Send an HTTP request and return `(status, text)`.

    HTTP error statuses are returned, not raised. Network failures (DNS, TLS, timeout,
    connection) raise `OSError`. The `User-Agent` is always set: Cloudflare in front of
    api.resend.com refuses some default client agents with HTTP 403 "error code: 1010".
    """
    merged = {'User-Agent': USER_AGENT, **(headers or {})}
    req = urllib.request.Request(url, data=body, method=method, headers=merged)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as response:  # noqa: S310 - fixed https URLs from settings
            return response.status, response.read().decode('utf-8', 'replace')
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode('utf-8', 'replace')
    except urllib.error.URLError as error:
        raise OSError(str(error.reason)) from error
