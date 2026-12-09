"""Game save views under `/api/game/` (2026-11-18). Every view except the leaderboard needs a
signed-in user and only ever touches that user's rows (see `game/saves.py` for the rules).

- `GET /slots/`, `POST /slots/` `{character}`, `DELETE /slots/` (all of the player's slots)
- `GET /slots/<id>/` (slot + documents), `DELETE /slots/<id>/`
- `POST /slots/<id>/commit/`: the one all-or-nothing write (documents, slot changes, receipt)
- `GET /account-docs/`, `PUT /account-docs/<key>/` (settings and operative progression)
- `GET /leaderboard/`: public; usernames and best scores only
- `GET /leaderboard/?trial=<key>`: public; usernames and fastest three-lap times for one circuit layout

Rate limits: `GAME_WRITES_PER_USER_PER_MINUTE` on writes per user and
`LEADERBOARD_PER_IP_PER_MINUTE` on the public leaderboard per client IP.
"""
from rest_framework.response import Response

from accounts.base import ApiView
from accounts.views import SignedInView
from accounts.throttles import GameWriteThrottle, LeaderboardThrottle

from . import saves
from .racing.trials import trial_leaderboard

_WRITES = (GameWriteThrottle,)


class GameView(SignedInView):
    """Signed-in view whose write methods are rate limited per user."""

    throttles_by_method = {'post': _WRITES, 'put': _WRITES, 'delete': _WRITES, 'patch': _WRITES}
    throttle_classes = ()


class SlotsView(GameView):
    """GET/POST/DELETE /slots/."""

    def get(self, request):
        return Response(saves.list_slots(request.user.id))

    def post(self, request):
        data = request.data if isinstance(request.data, dict) else {}
        return Response(saves.create_slot(request.user.id, data.get('character')), status=201)

    def delete(self, request):
        return Response({'deleted': saves.delete_slots(request.user.id)})


class SlotView(GameView):
    """GET/DELETE /slots/<id>/."""

    def get(self, request, slot_id):
        return Response(saves.get_slot(request.user.id, slot_id))

    def delete(self, request, slot_id):
        return Response({'deleted': saves.delete_slots(request.user.id, slot_id)})


class SlotCommitView(GameView):
    """POST /slots/<id>/commit/."""

    def post(self, request, slot_id):
        commit = saves.validate_commit(request.data)
        return Response(saves.commit_slot(request.user.id, slot_id, commit))


class AccountDocsView(GameView):
    """GET /account-docs/."""

    def get(self, request):
        return Response(saves.get_account_docs(request.user.id))


class AccountDocView(GameView):
    """PUT /account-docs/<key>/."""

    def put(self, request, key):
        saves.put_account_doc(request.user.id, key, request.data)
        return Response({'saved': key})


class LeaderboardView(ApiView):
    """GET /leaderboard/: public."""

    throttle_classes = (LeaderboardThrottle,)

    def get(self, request):
        trials = request.query_params.getlist('trial')
        # A repeated `?trial=` is passed on as a list so it is refused like any other bad key.
        board = saves.leaderboard() if not trials else trial_leaderboard(trials[0] if len(trials) == 1 else trials)
        response = Response(board)
        response['Cache-Control'] = 'no-store'
        return response
