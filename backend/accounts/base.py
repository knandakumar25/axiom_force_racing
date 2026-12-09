"""Base class for every API view in the project.

It keeps Express-era behaviour that DRF would otherwise change:
- an unsupported method answers 405 before anything else (authentication, throttling) runs;
- `early_throttle_classes` run before authentication, so a flood of bad tokens is still limited;
- bodies are read as JSON or form data and anything that is not an object counts as empty.
"""
from django.http import QueryDict
from rest_framework import exceptions
from rest_framework.views import APIView
from rest_framework.parsers import FormParser, JSONParser


class ApiView(APIView):
    """An `APIView` with no authentication or permissions unless a subclass sets them."""

    authentication_classes = []
    permission_classes = []
    parser_classes = [JSONParser, FormParser]
    #: Throttles checked before authentication (client-IP and username limits).
    early_throttle_classes = ()

    def initial(self, request, *args, **kwargs):
        """Run the method check and early throttles, then DRF's own authentication and checks."""
        method = request.method.lower()
        if method not in self.http_method_names or getattr(self, method, None) is None:
            raise exceptions.MethodNotAllowed(request.method)
        for throttle_class in self.early_throttle_classes:
            throttle_class().allow_request(request, self)
        super().initial(request, *args, **kwargs)

    def options(self, request, *args, **kwargs):
        """OPTIONS is a 405 here; cross-origin preflights are answered by the CORS middleware."""
        raise exceptions.MethodNotAllowed('OPTIONS')

    def get_throttles(self):
        """Throttles that run after authentication, chosen per HTTP method (`throttles_by_method`)."""
        by_method = getattr(self, 'throttles_by_method', {})
        classes = by_method.get(self.request.method.lower(), self.throttle_classes)
        return [cls() for cls in classes]


def body_of(request):
    """The request body as a plain dict (empty when the body is not a JSON object)."""
    data = request.data
    if isinstance(data, QueryDict):
        return data.dict()
    return data if isinstance(data, dict) else {}
