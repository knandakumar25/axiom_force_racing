# Testing and code rules

## Commands

Run from the repository root.

```powershell
unity open ./DriftCircuit
unity command --project-path ./DriftCircuit test run --mode all --async-tests true --timeout 1800
unity command --project-path ./DriftCircuit test status
./tools/check-guids.ps1
docker compose up -d --wait db backend
docker compose exec -T backend npm test
./tools/website-smoke.ps1
```

`check-guids.ps1` needs `uv` and the `unity-csharp-scripting` skill. It ignores the licensed vendor art, which has missing script references of its own.

## Unity rules

- Use the Windows Unity CLI for Editor work, imports and tests.
- The game must also work without the optional licensed Synty art.
- Time-trial record files must not change during other race modes; tests compare them byte for byte.

## API rules

- Rebuild after editing: `docker compose up -d --build backend`. Do not recreate a container the owner started without asking.
- This API and its data are separate from the main game's accounts stack.
- Read the PostgreSQL and Docker skills first.
