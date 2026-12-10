"""Routes under `/api/auth/epic/`; the trailing slash is optional, as elsewhere in this API."""
from django.urls import re_path

from .views import EpicDeleteView, EpicLinkView, EpicSignInView

urlpatterns = [
    re_path(r'^$', EpicSignInView.as_view()),
    re_path(r'^link/?$', EpicLinkView.as_view()),
    re_path(r'^delete/?$', EpicDeleteView.as_view()),
]
