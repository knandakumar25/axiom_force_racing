"""Root URLs: the API under `/api/`, the built website for everything else (when it has been
built), and a JSON 404 for anything that matches nothing."""
import mimetypes
from pathlib import Path

from django.conf import settings
from django.http import FileResponse, Http404
from django.urls import include, re_path
from django.views.static import serve

from accounts.views import HealthView, not_found


def website(request, path=''):
    """Serve the built website (`WEBSITE_DIST`): real files as they are, every other path as
    `index.html` so the single-page app's client-side routes survive a reload. API paths and
    missing builds get the JSON 404."""
    root = Path(settings.WEBSITE_DIST)
    if path.startswith('api/') or not (root / 'index.html').is_file():
        return not_found(request)
    candidate = (root / path).resolve()
    if path and candidate.is_file() and root.resolve() in candidate.parents:
        return serve(request, path, document_root=str(root))
    if '.' in Path(path).name:  # a missing asset is a 404, not the app shell
        raise Http404
    return FileResponse(open(root / 'index.html', 'rb'), content_type=mimetypes.types_map['.html'])


urlpatterns = [
    re_path(r'^api/health/?$', HealthView.as_view()),
    re_path(r'^api/auth/', include('accounts.urls')),
    # Only the racing API has the `epic` app.
    *([re_path(r'^api/auth/epic/', include('epic.urls'))] if 'epic' in settings.INSTALLED_APPS else []),
    re_path(r'^api/game/', include('game.urls')),
    re_path(r'^(?P<path>.*)$', website),
]
