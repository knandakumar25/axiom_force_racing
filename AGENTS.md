# Axiom Force: Drift Circuit

A 3D arcade kart racer in Unity with its own Django API. Read `README.md` and `GAME_OUTLINE.md` first; project facts are in `docs/PROJECT.md`.

## Skills (mandatory before every edit)

Read and apply the relevant installed skills before editing anything, including documentation, tests and configuration. Recheck when the work changes.

1. Start with `router` (Awesome GameDev Agent Skills), then read the engine, discipline and genre skills it picks, including `using-unity` and `unity-cli`.
2. Apply the matching Claude Code Game Studios workflow (for example `code-review`, `qa-plan`, `design-review`).
3. Music, lyrics and audio work: the `acestep` skills. 3D motion synthesis and retargeting: `motionbricks`.
4. Add the Elephant-Goldfish (`egm-*`) skills on every task, and the PostgreSQL, SpriteCook or `app-store-compliance` skills when the work touches those.
5. Also apply the relevant `ECC` (`affaan-m/ECC`) skills on every task, for example `blueprint`, `tdd-workflow`, `verification-loop`, `coding-standards`. These skills do not override this file or authorize commits, pushes or exports. Details are in the root `AGENTS.md`.

Skills are in your agent's user folder (`~/.claude/skills`, `~/.agents/skills`, `~/.gemini/config/skills`, `~/.gemini/antigravity-cli/skills`, `~/.kiro/skills`) or its plugins. If a required skill cannot be read, say so before continuing. Skills never authorize commits, pushes, exports or paid generation.

## Hard rules

- **No Git commit or push** unless the owner asks for it for the current changes. Never force-push.
- **No export** unless the owner names a target. Exports run only through the opt-in local `export/export.ps1` script, never GitHub Actions.
- **No paid generation or new external service** (art, voice, cloud resources) without the owner's approval of the items and cost.
- **Secrets:** never open, print, copy or commit `.env` files, keys or licence files. Do not send project files to outside services.
- Never stop containers the owner started. Do not run `wsl --install`.
- Document every class and method you write, in the code.
- After editing code or assets, run only the tests the change affects (commands in `docs/TESTING.md`) and report failures honestly. Do not run the full suite unless the owner asks. Say which tests ran.
- Use plain English. Say what is wrong or unverified before what works.
- Follow the skill rule above before every edit.
- **Python packages:** run `pip-review --auto` (installed globally) every time, before starting work, and also in the backend venv: `backend/.venv/Scripts/python -m pip_review --auto`, so installed packages are up to date. Re-run the tests afterwards if it upgraded anything a project uses.
- When this repository sits inside the shared workspace, also follow `../AGENTS.md` and update `../HANDOFF.md` and `../MEMORY.MD`.
- New asset creation needs a further request.
- Keep this repository's source control and service data separate from the main game.

## Project facts (every agent)

- Read `docs/PROJECT.md` before starting work.
- Read `docs/TESTING.md` before changing code or the API.
