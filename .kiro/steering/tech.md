---
inclusion: always
---

# Technology and commands

- Unity (URP, Input System), C#, project in `DriftCircuit/`. Version in `DriftCircuit/ProjectSettings/ProjectVersion.txt`.
- Express API and PostgreSQL in Docker (API on 127.0.0.1:8001, database on 5433). Copy `.env.example` to `.env` first.

```powershell
unity open ./DriftCircuit
unity command --project-path ./DriftCircuit test run --mode all --async-tests true --timeout 1800
unity command --project-path ./DriftCircuit test status
docker compose up -d --wait db backend
docker compose exec -T backend npm test
./tools/website-smoke.ps1
```

Run standalone C#/.NET tooling through the opt-in `csharp` Docker service. iOS needs a separately approved Mac workflow.
