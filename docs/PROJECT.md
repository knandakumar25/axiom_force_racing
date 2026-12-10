# Project facts

## Product

- Arcade kart racing in the Axiom Force world: drift for boost, shortcuts and power-ups. No story, dialogue or cutscenes.
- 48 circuits: eight in the City and Skyline Cups and 40 generated World Tour circuits in eight regional cups; Time Trial, Quick Race, Local Split and online rooms.
- Records work offline; signed-in players sync them through the racing API.

## Technology

- Unity (URP, Input System), C#, project in `DriftCircuit/`. The Editor version is in `DriftCircuit/ProjectSettings/ProjectVersion.txt`.
- Django API (Python venv in `backend/.venv`) and a local PostgreSQL (API on 127.0.0.1:8001, database on 5433). Copy `.env.example` to `.env` first.
- Standalone C#/.NET tooling runs with the locally installed .NET SDK.
- iOS needs a separately approved Mac workflow.

## Layout

| Path | Contents |
|---|---|
| `DriftCircuit/Assets/DriftCircuit/` | `Runtime/`, `Editor/`, `Scenes/`, `Resources/`, `Tests/` |
| `backend/` | Django API, migrations, tests |
| `tools/` | Check and smoke-test scripts |
| `export/` | Opt-in local exporter |

Commit Unity assets with their `.meta` files. Licensed vendor art, the Tripo plugin and the Epic Online Services plugin (used for Epic sign-in and achievements; see `README.md`) are local only.
