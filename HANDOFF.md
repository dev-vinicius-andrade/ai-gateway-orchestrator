# Handoff — AI Gateway Orchestrator

Status as of 2026-12-21 (branch `main`). Production-readiness work added after `0efb6ad`.
This file is the handoff record. `README.md` is the user-facing setup/API reference;
`CLAUDE.md` is the repo/agent guide. Do not duplicate their content here — link to it.

## What this is

Self-hosted home gateway that routes prompts to multiple AI providers in a
configured priority order, with failover, context summarization, and a React
manager UI. Backend: .NET 11 (`AiGatewayOrchestrator.slnx`, Domain / Application /
Infrastructure / Api), PostgreSQL 16. Frontend: React 19 + Vite + TypeScript
strict in `web/`. Deployed via Docker Compose (postgres + api + web/nginx).

## What was done (recent history, newest first)

- Token usage per gateway (`GET /api/usage`, History page), per-gateway model mappings
  (e.g. `haiku` to a cheap model), fallback models, restart policy and WSL autostart unit,
  PostgreSQL bound to localhost, Docker images built in CI, vitest 4 / jsdom 27.
- Production readiness — `docker-compose.prod.yml` (Production env, required DB password,
  no PostgreSQL/API host ports, restart policy), `.env.example`, trusted-proxy
  `X-Forwarded-For` for the login rate limit, `scripts/backup.sh` / `scripts/restore.sh`.
- `99e26a4`–`5990643` — README-only: Buy Me a Coffee banner / star request.
- `e357041` — Relay keeps retrying until a gateway answers, marks failing
  gateways down, tracks sessions.
- `70beb75` — First-run setup, admin login, managed API keys.
- `bdc7c51` — Model catalog combobox; gateways of server-disabled provider
  types locked.
- `2bc0fcd` — Provider credential fields shown; models loaded from typed
  credentials.
- `2c52cd1` — Per-gateway enable switch; server-enabled provider types.
- `62222d5` — Anthropic subscription refusal recognised in compatibility checks.
- `6274118` — Gateway compatibility checks page; `baseUrl` for `anthropic-api-key`.
- `8be186b` — `anthropic-api-key` gateway type.
- `070f1cb` — Anthropic-compatible `/v1/messages` relay with mid-stream takeover.
- `651858a` — Compose host ports configurable; Podman documented.
- Earlier: priority routing, failover history, prompt playground, API-key auth,
  encrypted gateway credentials, startup migrations.

## What is working (verified)

- Full stack runs under Podman Compose in Arch WSL (project `aigw`):
  postgres + api + web. Smoke test passed end-to-end: healthz 200, 401 without
  key, 503 with no gateways, 400 for unknown provider type, bad key reported as
  "HTTP 401: credentials rejected", failover served by gateway 2 with
  `attempts: 2`, history recorded both attempts, credentials stored as `enc:v1:`.
- First-run setup flow: one-time code logged by the API, admin creation,
  first API key shown once, session cookie auth, rate-limited setup/login.
- `/v1/messages` relay with mid-stream takeover, retry rounds, and session
  tracking (see `README.md` → "Use with Claude Code", "Session timeline").
- CI (`.github/workflows/ci.yml`): backend `dotnet build` + `dotnet test`,
  frontend `npm ci` + `npm run build` + `npm test -- --run`.

## What is missing / not verified

- **Claude Code has no usable gateway on the dev stack**: the `anthropic-subscription`
  gateway is switched off and no `anthropic-api-key` copies exist yet. With the retry
  loop, Claude Code now waits instead of failing. Create the copies on the
  Compatibility page ("Create Claude Code copy" on ghost-cli, 8token, no-token-limit).
- **Switch Claude Code to a managed key**: finish `/setup`, point Claude Code at
  `ANTHROPIC_BASE_URL=http://<host>:<web port>` with an `aigw_…` key, then drop the
  legacy `GATEWAY_API_KEY` (`dev-local-key`).
- **Retry loop, down-marking, mid-stream takeover with real traffic**: covered by tests
  only; one real Claude Code session (watch the Sessions page) would confirm them.
- **HTTPS**: not built in. Needed before the UI is reached over anything but localhost
  (TLS reverse proxy in front of the web port).
- **Proxmox deploy**: not done; `docker-compose.prod.yml` + `.env` + backups are ready for it.
- **OAuth token refresh**: not implemented. `claude setup-token` tokens are long-lived;
  likely enough to surface "token expired, paste a new one" instead of a refresh flow
  (confirm the token lifetime first).
- **Single API instance only**: gateway health locks are per process.
- Dropped / low value at home scale: batch reorder endpoint, load testing.
- Polish: no warning when leaving the Keys
  page while a new key is shown, `/impeccable` pass.

Resolved since the previous handoff:
- **Real Anthropic OAuth token**: verified 2026-12-10, a real `claude -p` request was
  served through the relay by the subscription gateway (the relay sends
  `anthropic-beta: oauth-2025-04-20`). Compatibility checks and the Playground still get a
  bare 429 because Anthropic accepts subscription tokens only on Claude Code's own
  requests; decided not to imitate Claude Code in test requests (verdict
  `claude-code-only`).
- **`.env.example`**: created.
- **Test counts** (2026-12-25): backend 1331 (Domain 226, Infrastructure 323,
  Application 530, Api 252), web 595 — all passing. The sandbox `.gitmodules` build
  error from the previous handoff is an environment problem, not code. On this machine
  run `dotnet` from outside the repo folder (global.json pins an SDK that is not
  installed): `dotnet test <abs path>/AiGatewayOrchestrator.slnx`.

## Next steps (in order)

1. Create the Claude Code copies, finish `/setup`, move Claude Code to a managed key.
2. Run one real Claude Code session and check the Sessions page (retry, takeover, health).
3. Proxmox deploy with `docker-compose.prod.yml`, a TLS reverse proxy, and a scheduled
   `scripts/backup.sh` copied off the host.
4. Decide on token expiry handling for `anthropic-subscription`.

## How to run / verify

```sh
# Backend
dotnet build AiGatewayOrchestrator.slnx
dotnet test AiGatewayOrchestrator.slnx
dotnet run --project src/AiGatewayOrchestrator.Api   # :8080

# Frontend (web/)
cd web && npm install && npm run dev   # Vite, proxies /api to :8080
npm run build
npm test -- --run

# Full stack
docker compose up --build              # UI :3000, API :8080, PG 127.0.0.1:5432
# PG from other machines: POSTGRES_BIND_ADDRESS=0.0.0.0 (change POSTGRES_PASSWORD first)
# Podman: POSTGRES_HOST_PORT=15432 API_HOST_PORT=18080 WEB_HOST_PORT=13000 \
#         podman-compose -p aigw up -d --build

# Production (copy .env.example to .env, set POSTGRES_PASSWORD)
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build

# Backup / restore (stack running; COMPOSE="podman-compose -p aigw" for Podman)
scripts/backup.sh ./backups
scripts/restore.sh ./backups/aigw-<timestamp>
```

First run: open the UI, enter the one-time setup code from the API log
(`docker compose logs api | grep "setup code"`), create the admin, copy the
first API key shown once. `dpkeys` volume holds Data Protection keys — do not
delete it without re-entering gateway credentials.

## Conventions

- No AI attribution in commits or PRs: no `Co-Authored-By`, no "generated by"
  lines (see `CLAUDE.md`).
- Commits are small and descriptive; `main` is the only branch in use.
- Provider types: `anthropic-subscription` (OAuth token), `anthropic-api-key`,
  `api-key` (generic). Credentials are write-only in the API; `providerType`
  is create-only.
