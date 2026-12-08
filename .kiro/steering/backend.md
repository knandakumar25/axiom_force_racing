---
inclusion: fileMatch
fileMatchPattern: ["backend/**/*", "compose.yaml"]
---

# Racing API

- Rebuild after editing: `docker compose up -d --build backend`. Tests: `docker compose exec -T backend npm test`.
- This API and its data are separate from the main game's accounts stack.
- Read the PostgreSQL and Docker skills first.
