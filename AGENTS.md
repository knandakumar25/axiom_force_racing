# Axiom Force: Drift Circuit

A 3D arcade kart racer in Unity with its own Express API. Read `README.md` and `GAME_OUTLINE.md` first; project facts are in `.kiro/steering/`.

## Hard rules

- **No Git commit or push** unless the owner asks for it for the current changes. Never force-push.
- **No export** unless the owner names a target. Exports run only through the opt-in Docker `export` service, never GitHub Actions.
- **No paid generation or new external service** (art, voice, cloud resources) without the owner's approval of the items and cost.
- **Secrets:** never open, print, copy or commit `.env` files, keys or licence files. Do not send project files to outside services.
- Never stop containers the owner started. Do not run `wsl --install`.
- Document every class and method you write, in the code.
- After editing code or assets, run the tests in `.kiro/steering/tech.md` and report failures honestly.
- Use plain English. Say what is wrong or unverified before what works.
- Read the relevant installed skills before editing (start with the `router` skill).
- When this repository sits inside the shared workspace, also follow `../AGENTS.md` and update `../HANDOFF.md` and `../MEMORY.MD`.

- The game is at an early stage: new asset creation needs a further request.
- Keep its source control and service data separate from the main game.

## Project facts (every agent)

The files in `.kiro/steering/` are plain Markdown and are the single source of project facts for all agents, not only Kiro.

- Read `product.md`, `tech.md` and `structure.md` there before starting work.
- `.kiro/steering/backend.md` before changing `backend/**/*`, `compose.yaml`
- `.kiro/steering/unity.md` before changing `DriftCircuit/**/*.cs`, `DriftCircuit/**/*.shader`
