# Handoff — AI Gateway Orchestrator

Status as of `99e26a4` (2026-12-20, branch `main`, fast-forwarded from `origin/main`).
This file is the handoff record. `README.md` is the user-facing setup/API reference;
`CLAUDE.md` is the repo/agent guide. Do not duplicate their content here — link to it.

## What this is

Self-hosted home gateway that routes prompts to multiple AI providers in a
configured priority order, with failover, context summarization, and a React
manager UI. Backend: .NET 11 (`AiGatewayOrchestrator.slnx`, Domain / Application /
Infrastructure / Api), PostgreSQL 16. Frontend: React 19 + Vite + TypeScript
strict in `web/`. Deployed via Docker Compose (postgres + api + web/nginx).

## What was done (recent history, newest first)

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

- **Real Anthropic OAuth token test** — pending. Compatibility checks and the
  Playground send their own requests and get a bare HTTP 429
  `rate_limit_error` (no `anthropic-ratelimit-unified-*` headers); the relay
  forwards Claude Code's own requests untouched, so subscription tokens work
  there. May need an `anthropic-beta` header for direct checks.
- **Anthropic OAuth token refresh** — open decision, not implemented.
  `AnthropicAuth` sends `oauthAccessToken` as Bearer; no refresh flow exists.
- **`.env.example`** — not created.
- **Batch reorder endpoint** — not done (gateways are reordered one at a time).
- **Load testing** — not done.
- **Proxmox deploy** — not done (Podman/Compose path only; see
  `docker-compose.yml`).
- **`/impeccable` polish pass** — not done.
- **Test counts**: web verified 2026-12-20 — 526 tests, 45 files, all passing
  (`cd web && npm test -- --run`). Backend not re-verified in this session:
  the sandboxed build fails on the `.gitmodules` placeholder
  (`Access to the path '.../.gitmodules' is denied` from SourceLink git info),
  not on code. Re-run `dotnet test AiGatewayOrchestrator.slnx` outside the
  sandbox (or with `/p:EnableSourceLink=false`) and record the count here.
  Last recorded backend count: 371 (vault log `2026-12-09-podman-compose-wsl-run.md`).

## Next steps (in order)

1. Run the suites and record fresh counts:
   `dotnet test AiGatewayOrchestrator.slnx` and `cd web && npm test -- --run`.
   Update the counts above.
2. Test a real Anthropic OAuth token against `/v1/messages` and `/v1/models`
   (check whether an `anthropic-beta` header is needed for direct checks).
3. Decide on OAuth token refresh; if yes, design before coding (see
   `src/AiGatewayOrchestrator.Infrastructure/Providers/AnthropicAuth.cs`).
4. Create `.env.example` from `docker-compose.yml` environment variables.
5. Add batch reorder endpoint if still wanted; then load-test and plan the
   Proxmox deploy.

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
docker compose up --build              # UI :3000, API :8080, PG :5432
# Podman: POSTGRES_HOST_PORT=15432 API_HOST_PORT=18080 WEB_HOST_PORT=13000 \
#         podman-compose -p aigw up -d --build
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
