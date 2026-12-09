"""Cross-origin headers (any origin, no credentials), as `django-cors-headers` defaults did."""
from django.http import HttpResponse

CORS_HEADERS = 'accept, authorization, content-type, user-agent, x-csrftoken, x-requested-with'
CORS_METHODS = 'DELETE, GET, OPTIONS, PATCH, POST, PUT'


class CorsMiddleware:
    """Allow cross-origin calls from any site; the API uses Bearer tokens, not cookies, so no
    credentials are allowed. A preflight (`OPTIONS` with `Access-Control-Request-Method`) is
    answered here and never reaches a view."""

    def __init__(self, get_response):
        self.get_response = get_response

    def __call__(self, request):
        if not request.headers.get('origin'):
            return self.get_response(request)
        if request.method == 'OPTIONS' and request.headers.get('access-control-request-method'):
            response = HttpResponse(status=200)
            response['Access-Control-Allow-Headers'] = CORS_HEADERS
            response['Access-Control-Allow-Methods'] = CORS_METHODS
            response['Access-Control-Max-Age'] = '86400'
        else:
            response = self.get_response(request)
        response['Access-Control-Allow-Origin'] = '*'
        response['Vary'] = 'Origin'
        return response
