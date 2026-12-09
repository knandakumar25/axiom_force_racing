# Browser test tools

The Playwright browser sign-in test (website `playwright/README.md`) uses a throwaway API:

- `python manage.py e2e_server --settings=config.e2e_settings` (from `backend/`) serves the real API on port 8002 with
  test-only `/__test__/` routes (`ready`, `mail`, `seed`, `expire-codes`, `stop`; see `config/e2e_urls.py`). It needs a Clerk development key
  (`CLERK_SECRET_KEY` starting `sk_test_`), recreates the disposable database `test_browser_handoff` at start and drops it on stop. It refuses to run against any other database.
- [e2e_proxy.py](./e2e_proxy.py) listens on `E2E_PROXY_PORT` (default 8003) and forwards only `/api/` to port 8002, so a Windows game process can reach the test API without the `/__test__/` routes.

Neither belongs to normal startup. Running `e2e_server` force-drops and recreates `test_browser_handoff`; it needs a PostgreSQL role with CREATEDB.
Not yet run against a real Clerk development instance.
