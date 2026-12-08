# Project facts

## Product

- Arcade kart racing in the Axiom Force world: drift for boost, shortcuts and power-ups. No story, dialogue or cutscenes.
- Eight circuits in the City and Skyline Cups; Time Trial, Quick Race, Local Split and online rooms.
- Records work offline; signed-in players sync them through the racing API.

## Technology

- Unity (URP, Input System), C#, project in `DriftCircuit/`. The Editor version is in `DriftCircuit/ProjectSettings/ProjectVersion.txt`.
- Express API and PostgreSQL in Docker (API on 127.0.0.1:8001, database on 5433). Copy `.env.example` to `.env` first.
- Standalone C#/.NET tooling runs through the opt-in `csharp` Docker service.
- iOS needs a separately approved Mac workflow.

## Layout

| Path | Contents |
|---|---|
| `DriftCircuit/Assets/DriftCircuit/` | `Runtime/`, `Editor/`, `Scenes/`, `Resources/`, `Tests/` |
| `backend/` | Express API, SQL migrations, tests |
| `tools/` | Check and smoke-test scripts |
| `unity/`, `export/` | Headless Editor image and opt-in exporter |

Commit Unity assets with their `.meta` files. Licensed vendor art and the Tripo plugin are local only.
