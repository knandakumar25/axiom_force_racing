"""URLs under `/api/game/`. Each path works with or without its trailing slash."""
from django.urls import re_path

from . import views

urlpatterns = [
    re_path(r'^slots/?$', views.SlotsView.as_view()),
    re_path(r'^slots/(?P<slot_id>[^/]+)/commit/?$', views.SlotCommitView.as_view()),
    re_path(r'^slots/(?P<slot_id>[^/]+)/?$', views.SlotView.as_view()),
    re_path(r'^account-docs/?$', views.AccountDocsView.as_view()),
    re_path(r'^account-docs/(?P<key>[^/]+)/?$', views.AccountDocView.as_view()),
    re_path(r'^leaderboard/?$', views.LeaderboardView.as_view()),
]
