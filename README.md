<div align="center">

If you support my work and want to keep me motivated to continue developing useful open source tools, consider leaving a GitHub star. ⭐ And if you really think it is worth it, support me by [buying me a coffee](https://buymeacoffee.com/andradev.io). ☕

<a href="https://buymeacoffee.com/andradev.io"><img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" height="48"></a>

</div>

# AI Gateway Orchestrator

A self-hosted gateway that routes prompts to several AI providers in a configured priority order. If the gateway with the highest priority fails, the request goes to the next one, along with a summary of the conversation so far. Provider subscriptions and API keys are stored in one place, and a web manager UI sets the order, model, effort level and ultra mode for each gateway.

It is meant for a single operator on a home network.

## Architecture

- **API** (`src/`, .NET 11): Domain, Application (routing engine, context summarizer), Infrastructure (EF Core + Npgsql, provider adapters) and Api (controllers, `Program.cs`) layers. It applies EF Core migrations itself at startup.
- **Database**: PostgreSQL 16.
- **Manager UI** (`web/`, React 19 + Vite + TypeScript). In Docker, nginx serves the built UI and proxies `/api/*` and `/v1/*` to the API. The browser signs in with the admin session cookie; nginx holds no secret.

```
browser --> web (nginx :80, host :3000) --/api/*, /v1/*--> api (:8080) --> postgres (:5432)
                                                                   |
                                                                   +--> AI providers
```

## Quick start (Docker Compose)

Requirements: Docker with Compose v2.

```sh
docker compose up --build
```

No secret has to be generated. On first start the API writes a one-time setup code to its log:

```sh
docker compose logs api | grep "setup code"
# Podman: podman logs <api container> 2>&1 | grep "setup code"
```

```
First-run setup code: ABCD-EFGH-JKLM. Open the web UI and enter it on the setup page.
```

1. Open the manager UI. Until an admin exists every page leads to **/setup**.
2. Enter the setup code (case, spaces and dashes do not matter), a username and a password (at least 12 characters).
3. The UI signs you in and shows your first API key, named "Claude Code", **once**. Copy it: it is stored only as a hash and cannot be shown again (you can create more keys on the **Keys** page).

The code lives in memory only: a restart replaces it, five wrong attempts replace it (the new one is logged the same way), and once setup is done no code is issued again. Lost the admin password? See [Recovery](#recovery).

- Manager UI: http://localhost:3000
- API: http://localhost:8080 (every call except `GET /healthz` and the setup / login endpoints needs a session or an API key, see [Authentication](#authentication))
- PostgreSQL: localhost:5432 (user/password/db `aigateway` / `aigateway_dev` / `aigateway`), reachable from this machine only. To reach it from other machines, change `POSTGRES_PASSWORD` and set `POSTGRES_BIND_ADDRESS=0.0.0.0`.

Ports already taken on your machine? Override the host side with `POSTGRES_HOST_PORT`, `API_HOST_PORT` and `WEB_HOST_PORT` (defaults 5432, 8080, 3000).

Podman works too (tested with podman-compose 1.6 in WSL):

```sh
POSTGRES_HOST_PORT=15432 API_HOST_PORT=18080 WEB_HOST_PORT=13000 podman-compose -p aigw up -d --build
```

The UI is then at http://localhost:13000. nginx reads the container DNS resolver from `/etc/resolv.conf` at start, so the `/api` proxy works under both Docker and Podman.

### Start with WSL

Nothing starts Podman containers after WSL restarts. With systemd enabled in WSL and the stack already created by root (rootful Podman), install a boot unit from the repository root:

```sh
sudo scripts/install-wsl-autostart.sh              # project aigw; pass another name as an argument
sudo scripts/install-wsl-autostart.sh --uninstall  # remove it again
```

`aigw.service` starts only this project's existing containers: PostgreSQL first, then the API and the web UI once the database accepts connections. It never creates or recreates containers, and stopping the unit does not stop them. Containers you stopped by hand before the restart are started too. Its log is in `journalctl -u aigw.service`. Do not enable `podman-restart.service` for this: it starts every container on the machine that has a restart policy.

Windows does not start WSL by itself: the gateway comes up when something first opens the distribution, such as a terminal or a scheduled task at logon that runs `wsl -d <distro> true`.

The compose file sets `restart: unless-stopped`, so a crashed container restarts on its own. Containers created before that setting was added get it when `podman-compose up` recreates them.

Named volumes: `pgdata` (database) and `dpkeys` (Data Protection key ring, which is needed to decrypt stored credentials). Do not delete `dpkeys` unless you are prepared to enter every gateway credential again.

## Production and backups

For anything beyond trying it out, use the production override:

```sh
cp .env.example .env        # set POSTGRES_PASSWORD (before the first start) and the ports
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
```

`docker-compose.prod.yml` runs the API as `Production`, requires `POSTGRES_PASSWORD` from `.env`, publishes no host port for PostgreSQL or the API (browsers and Claude Code use the web port, where nginx proxies `/api` and `/v1`), and restarts every container after a crash or reboot. Add a TLS reverse proxy in front of the web port before reaching the UI over anything but localhost.

Back up regularly and keep copies off the host:

```sh
scripts/backup.sh ./backups                  # writes backups/aigw-<UTC timestamp>/
scripts/restore.sh ./backups/aigw-<timestamp>
```

A backup holds `database.dump` (pg_dump) and `dpkeys.tar.gz` (the Data Protection key ring). Keep them together: without the key ring the saved provider credentials cannot be decrypted. Both scripts use `docker compose` by default; set `COMPOSE`, e.g. `COMPOSE="podman-compose -p aigw"` or `COMPOSE="docker compose -f docker-compose.yml -f docker-compose.prod.yml"`. `restore.sh` replaces all current data, asks for confirmation (`--yes` skips it), copies the key ring into the api container, stops the api, runs `pg_restore --clean` and starts the api again.

## Local development

Backend (solution `AiGatewayOrchestrator.slnx`):

```sh
dotnet build AiGatewayOrchestrator.slnx
dotnet test AiGatewayOrchestrator.slnx
dotnet test tests/AiGatewayOrchestrator.Domain.Tests          # one test project
dotnet run --project src/AiGatewayOrchestrator.Api            # listens on 8080
dotnet ef migrations add <Name> --project src/AiGatewayOrchestrator.Infrastructure
```

For a local database only: `docker compose up postgres`.

When running the API outside Docker, set at least `DataProtection__KeysPath` (any writable directory that persists between runs: it also keeps sessions valid across restarts). The first-run setup code appears in the console output.

Frontend (`web/`):

```sh
cd web
npm install
npm run dev        # Vite dev server; proxies /api to http://localhost:8080
npm run build
npm test           # vitest + @testing-library/react
npx vitest run src/pages/DashboardPage.test.tsx               # one test file
```

The Vite dev proxy forwards `/api` and `/v1` to `http://localhost:8080` unchanged; the UI signs in with the session cookie like in Docker (first-run setup, then login).

## Manager UI

- **Dashboard**: gateways in priority order with a live reachability badge and the failure reason.
- **Gateways**: create, edit, delete and reorder gateways; set model, effort and ultra mode; enter credentials (write-only).
- **History**: every routed prompt with its attempts, so a failover shows which gateway failed and why.
- **Playground**: send one test prompt through the gateway and see which model answered.

## Configuration

ASP.NET configuration keys map to environment variables with `__` as the section separator.

| Environment variable | Used by | Default in compose | Description |
| --- | --- | --- | --- |
| `POSTGRES_HOST_PORT`, `API_HOST_PORT`, `WEB_HOST_PORT` | compose | `5432`, `8080`, `3000` | Host ports published for PostgreSQL, the API and the UI. |
| `GATEWAY_API_KEY` | compose | empty | Optional, legacy. Compose passes it to the API as `Auth__ApiKey`. Leave it unset on new installs. |
| `Auth__ApiKey` | API | `${GATEWAY_API_KEY:-}` | Optional, legacy. A shared key accepted in `X-Api-Key` like a managed key, kept so existing installs keep working. While it is set the API logs a warning at startup and the Keys page shows a banner. Create a managed key, switch your clients to it and remove the variable. |
| `Auth__SessionDays` | API | `7` | Lifetime of the admin session cookie in days, sliding (each use extends it). At least 1. |
| `Auth__ResetAdmin` | API | unset | Recovery only. `true` deletes every admin account at startup so first-run setup runs again with a new code (API keys and gateways are kept). Remove it after use, otherwise every restart deletes the admin again. |
| `ForwardedHeaders__KnownNetworks` | API | `10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,fd00::/8` | Comma-separated CIDR ranges of reverse proxies whose `X-Forwarded-For` / `X-Forwarded-Proto` the API trusts (last hop only), so the login rate limit and logs see each client's address. Unset trusts nothing. An invalid range stops startup. |
| `POSTGRES_PASSWORD` | compose | `aigateway_dev` | Database password, used by PostgreSQL and the API's connection string. PostgreSQL applies it only when it creates the `pgdata` volume. Required by `docker-compose.prod.yml`. |
| `POSTGRES_BIND_ADDRESS`, `API_BIND_ADDRESS` | compose | `127.0.0.1`, `0.0.0.0` | Host interface the PostgreSQL and API ports listen on. Set `POSTGRES_BIND_ADDRESS=0.0.0.0` to reach the database from other machines. No effect with `docker-compose.prod.yml`, which publishes neither port. |
| `DataProtection__KeysPath` | API | `/keys` (volume `dpkeys`) | Directory for the ASP.NET Data Protection key ring used to encrypt stored credentials. Must be persistent. |
| `ConnectionStrings__GatewayDb` | API | `Host=postgres;Port=5432;Database=aigateway;Username=aigateway;Password=aigateway_dev` | PostgreSQL connection string. |
| `Summarization__BaseUrl` | API | empty | Optional. Base URL of an OpenAI-compatible endpoint used to summarize context on failover. |
| `Summarization__ApiKey` | API | empty | Optional. API key for the summarization endpoint. |
| `Summarization__Model` | API | empty | Optional. Model used for summarization. |
| `ApiKeyGateway__BaseUrl` | API | `https://api.openai.com` | Default OpenAI-compatible service, used only by `GET /api/models/api-key` (model list on the create form). |
| `ApiKeyGateway__ApiKey` | API | empty | API key for that listing. Without it the create form falls back to manual model entry. |
| `RoutingHistory__MaxEntries` | API | `1000` | Number of routing history entries kept; older ones are deleted. |
| `AnthropicGateway__BaseUrl` | API | `https://api.anthropic.com` | Base URL of the Anthropic API used by every `anthropic-subscription` gateway and every `anthropic-api-key` gateway without its own `baseUrl` credential (prompts, model listing and the `/v1/messages` relay). Point it at a fake server for smoke tests. |
| `GatewayCompatibility__CheckTimeout` | API | `00:01:30` | Deadline of each compatibility check (`POST /api/gateway-configurations/{id}/compatibility`); the three checks run one after another. |
| `GatewayCompatibility__UseClaudeCodeCli` | API | `true` | Test `anthropic-subscription` gateways by running the official Claude Code CLI (`claude -p`, installed in the API image) with the stored token in `CLAUDE_CODE_OAUTH_TOKEN`. Anthropic refuses hand-made requests with a subscription token, so without the CLI those checks always fail with 429. Build the image with `--build-arg INSTALL_CLAUDE_CODE=false` to leave the CLI out. |
| `GatewayCompatibility__ClaudeCodeCliTimeout` | API | `00:01:30` | Deadline of one Claude Code CLI run. |
| `GatewayCompatibility__ClaudeCodeCliPath` | API | `claude` | The CLI executable: a name on PATH or a path. |
| `MessagesRelay__FirstEventTimeoutSeconds` | API | `60` | `/v1/messages` relay: seconds a gateway may take to send response headers and the first event of a streamed reply before the relay fails over. |
| `MessagesRelay__CompleteReplyTimeoutSeconds` | API | `600` | `/v1/messages` relay: seconds a non-streamed call (`"stream": false`, `count_tokens`) may take for the whole reply before the relay fails over. |
| `MessagesRelay__StreamIdleTimeoutSeconds` | API | `120` | `/v1/messages` relay: longest silence, in seconds, between two events of a streamed reply (`ping` events count) before the gateway is treated as dead. |
| `MessagesRelay__RetryDelays` | API | `00:00:02,00:00:05,00:00:15,00:00:30` | `/v1/messages` relay: waits between retry rounds (see [Retry rounds](#retry-rounds)); the last value repeats forever. Comma-separated positive `hh:mm:ss` values. Empty turns the retry loop off (one round, as before). |
| `MessagesRelay__StreamMaxRetryDuration` | API | `00:00:00` | How long a streamed call keeps retrying before it ends with an `error` event. `00:00:00` means no limit. |
| `MessagesRelay__NonStreamMaxRetryDuration` | API | `00:05:00` | How long a non-streamed call (`"stream": false`, `count_tokens`) keeps retrying before the relay answers 529. `00:00:00` means no limit. |
| `Gateways__Health__FailureThreshold` | API | `10` | Consecutive failures that mark a gateway down (see [Gateway health](#gateway-health)). At least 1. |
| `Gateways__Health__Cooldowns` | API | `00:01:00,00:05:00,00:15:00` | Down period of the 1st, 2nd, 3rd... time a gateway is marked down. The number of values is `maxTrips`: one more trip switches the gateway off. Comma-separated positive `hh:mm:ss` values, at least one. |
| `Gateways__Health__TripResetAfter` | API | `01:00:00` | A success clears the trip count when the last trip is older than this. |
| `Gateways__Health__NewSessionAfter502` | API | `3` | Consecutive HTTP 502 answers from one gateway after which the relay opens a new upstream session to it (see [New upstream session after 502s](#new-upstream-session-after-502s)). At least 1. |
| `Sessions__StorePromptPreview` | API | `true` | Store the first 200 characters of the last user text of each `/v1/messages` call in the session timeline (database only, never logged). `false` stores no prompt text. |
| `Sessions__RetentionDays` | API | `30` | Days session timeline events are kept; an hourly background job deletes older ones. At least 1. |
| `ModelCatalog__GatewayTimeout` | API | `00:00:10` | Deadline of each gateway's model listing in `GET /api/models/catalog`. |
| `ModelCatalog__CacheDuration` | API | `00:10:00` | How long `GET /api/models/catalog` serves its in-memory copy. |
| `Gateways__EnabledProviderTypes` | API | empty | Comma-separated provider types the server may use, e.g. `anthropic-api-key,api-key` (case-insensitive, spaces ignored). Empty or unset enables every type. Gateways of a type left out stay stored and editable but are inactive (see [Active gateways](#active-gateways)). A name that is not a known provider type stops the API at startup with a message listing the known types. |

The compose file reads all of these from the shell or from a `.env` file next to `docker-compose.yml`. Keep `.env` out of version control.

## Provider types and credentials

A gateway configuration has a `providerType`, which is set when it is created, must be one of the types below and cannot be changed later, and a credentials map. Name (max 256 characters), provider type (128) and model id (256) must not be blank; invalid input returns 400. Gateways with the same priority are tried oldest first.

Besides its primary `modelId`, a gateway may list up to 10 `fallbackModelIds`, tried in order on the same gateway before the next gateway (see [Fallback models](#fallback-models)). Each entry is trimmed, must not be blank or longer than 256 characters, and must differ (ignoring case) from the other entries and from `modelId`. On create, an omitted or `null` list means none. On update, omitting the field (or sending `null`) keeps the stored list and `[]` clears it; when `modelId` and `fallbackModelIds` are sent together they are checked against each other, so one request can promote a fallback to primary. Changing only `modelId` to a model that is already one of the fallbacks is refused with 400 (the model is not silently removed from the fallbacks). Every configuration response carries `fallbackModelIds` (an empty array when there are none). Compatibility checks test the primary model only.

A gateway may also list up to 10 ordered `modelMappings`, e.g. `[{ "match": "haiku", "modelId": "claude-haiku-5-5" }]`, which the Messages relay applies to the model the client asks for (see [Model mappings](#model-mappings)). Both values are trimmed and must not be blank; `match` is at most 64 characters and unique ignoring case, `modelId` at most 256 characters and may equal the primary model or a fallback. Create, update and responses treat the list like `fallbackModelIds`: omitted or `null` means none on create and keeps the stored list on update, `[]` clears it, and every response carries it (an empty array when there are none).

Each gateway has an `enabled` switch (default `true`; optional on create and update, where omitting it keeps the stored value).

Credentials are write-only: the API never returns their values. Every configuration response carries `credentialKeys` (the names of the stored credentials: the provider type's declared keys in display order, then any other key alphabetically) and `baseUrl` (the stored `baseUrl` credential, an address rather than a secret, or `null`). Each provider type declares its credential fields (listed by `GET /api/provider-types`); after a create or update every required key must have a non-blank value, otherwise the API returns 400 `Missing required credential '<key>' for provider type '<type>'.` Keys the provider type does not declare are allowed and stored. On update (`PUT`) credentials change per key: an entry with a non-blank value sets or replaces that key, a blank value keeps the stored one, and an omitted or empty `credentials` map keeps everything; the optional `removeCredentialKeys` array deletes keys and is applied before `credentials`. Removing a required key without setting it again returns 400.

| `providerType` | Credential keys | Behaviour |
| --- | --- | --- |
| `anthropic-subscription` | `oauthAccessToken` (required) | Calls `https://api.anthropic.com/v1/messages` (base URL: `AnthropicGateway__BaseUrl`) with the token as a Bearer token. Models are listed from `https://api.anthropic.com/v1/models` with the gateway's own token; without a token the fixed list (Claude Fable 5.2, Opus 5.5, Sonnet 5.5, Haiku 5.5) is shown. Effort is passed through as `low`/`medium`/`high`/`max`. |
| `anthropic-api-key` | `apiKey` (required), `baseUrl` (optional) | Same as `anthropic-subscription`, but authenticates with an Anthropic API key (pay per token, e.g. company billing) sent as `x-api-key`, without the OAuth beta. With a `baseUrl` (absolute http(s) URL) it calls an Anthropic-compatible service instead, at `{baseUrl}/v1/messages` and `{baseUrl}/v1/models` (prompts, model listing and the `/v1/messages` relay), and sends the key both as `x-api-key` and as `Authorization: Bearer`, since such services differ on which one they read. An invalid `baseUrl` makes every call to that gateway fail without sending anything. `anthropic-subscription` ignores `baseUrl`: subscription tokens only ever go to Anthropic. |
| `api-key` | `baseUrl` (required), `apiKey` (required) | Calls `{baseUrl}/v1/chat/completions` on any OpenAI-compatible service with the key as a Bearer token. Models come from `{baseUrl}/v1/models` of that gateway; `ApiKeyGateway__BaseUrl` is only used when listing by provider type, before a gateway exists. Effort `max` is sent as `high`. |

### Active gateways

A gateway is **active** when its own `enabled` switch is on **and** its provider type is enabled by `Gateways__EnabledProviderTypes`. Only active gateways are used by prompt routing (`POST /api/prompts`), the Claude Code relay (`POST /v1/messages` and `count_tokens`) and the status probe; inactive ones never appear in the routing history attempts. An active gateway that is currently marked down (see [Gateway health](#gateway-health)) is skipped the same way until its down period ends. Compatibility checks run on any gateway, so a gateway can be checked before it is turned on. Every configuration response carries both flags: `enabled` (the gateway's switch) and `providerTypeEnabled` (the server configuration).

While a provider type is disabled by the server configuration, its gateways cannot be switched on: create, update and `PATCH .../enabled` return 400 for `enabled: true` on a gateway that is off. New gateways (and Claude Code copies) of that type start switched off. Switching off is always allowed, and a gateway that was already on keeps its stored switch (it is still inactive).

### Gateway health

The API keeps a health record per gateway (table `GatewayHealth`, created on the first report, deleted with the gateway) and acts as a circuit breaker:

- **Failure**: anything that makes the relay or prompt routing move on to the next gateway: a network error, a timeout, HTTP 401, 403, 404, 408, 409, 429, 5xx or 529, a stream that dies mid-reply. HTTP 400 and 413 (the request's own fault), a client that disconnects and a gateway skipped because it is inactive or down do not count. A model-level failure (see [Fallback models](#fallback-models)) counts only on the gateway's last model: a 404 on the primary model followed by a success on a fallback leaves the gateway healthy.
- **Marked down**: after `Gateways__Health__FailureThreshold` (10) consecutive failures the gateway is marked down (a "trip") for the cooldown of that trip (`Gateways__Health__Cooldowns`: 1, 5, then 15 minutes). While down it is skipped by the relay, prompt routing and the status probe (`status: "down"`, `detail` `marked down until 14:05:00 UTC (trip 2 of 3): <last failure reason>`). When the period ends the gateway is on trial: its next call decides, a success brings it back up, a single failure marks it down again with the next cooldown.
- **Switched off (parked)**: one trip more than there are cooldowns (the 4th by default) switches the gateway off (`enabled: false`) and clears its health; it stays off until you turn it on again.
- A success clears the failure streak, and also the trip count when the last trip is older than `Gateways__Health__TripResetAfter` (1 hour).
- Switching a gateway on (update or `PATCH .../enabled` with `enabled: true` on a gateway that was off) clears its health record, and so does `POST /api/gateway-configurations/{id}/health/reset` (brings a down gateway back at once).
- Several requests can report on the same gateway at the same moment; each report is applied one at a time per gateway, so no failure is lost. The lock lives in the API process: run a single API instance.

Every configuration response carries the gateway's `health`:

```json
"health": {
  "state": "down",
  "downUntil": "2026-12-10T14:05:00+00:00",
  "consecutiveFailures": 0,
  "tripCount": 2,
  "maxTrips": 3,
  "lastFailureAt": "2026-12-10T14:00:00+00:00",
  "lastFailureReason": "HTTP 529",
  "lastSuccessAt": "2026-12-10T13:41:12+00:00"
}
```

- `state`: `up`, `down` (until `downUntil`) or `trial` (a down period ended and no call has succeeded since).
- `tripCount`: how many times in a row the gateway has been marked down; `maxTrips`: the number of cooldowns (`Gateways__Health__Cooldowns`, 3 by default), so the UI can show "trip 2/3". The trip after `maxTrips` switches the gateway off.
- `lastFailureReason` is at most 300 characters and never contains a credential. Timestamps are `null` until the event happened.

## Authentication

Authentication is always on, in every environment. There are two ways in:

- **Admin session** (the manager UI): `POST /api/auth/login` (or a successful `POST /api/setup`) sets the `aigw_session` cookie: HttpOnly, `SameSite=Strict`, `Secure` when the request came over HTTPS, path `/`, persistent with a sliding lifetime of `Auth__SessionDays` days (7). The cookie is encrypted with the Data Protection key ring. Every request re-checks that the admin still exists and that the password has not changed since sign-in, so a password change signs out every other session and `Auth__ResetAdmin` signs out all of them.
- **API key** (Claude Code, scripts): send the key in `X-Api-Key` (Claude Code's `x-api-key` works, header names are case-insensitive). Managed keys look like `aigw_` followed by 43 characters; the API stores only their SHA-256 hash and a short prefix for display, and records when each key was last used (at most once a minute). The legacy `Auth__ApiKey`, while set, is accepted too.

A request that carries `X-Api-Key` is judged by the key alone (a session cookie on the same request is ignored); any other request is judged by its session cookie. Failures are ProblemDetails: 401 without valid credentials, 403 when an API key calls a session-only endpoint. The API never redirects.

| Endpoints | Who may call |
| --- | --- |
| `GET /healthz`, `GET /api/setup/status`, `POST /api/setup`, `POST /api/auth/login` | Anyone. |
| `/api/api-keys*`, `GET /api/auth/me`, `PUT /api/auth/password`, `POST /api/auth/logout` | Admin session only: an API key cannot mint or revoke keys or touch the admin account. |
| Every other `/api/*` endpoint and `/v1/*` | Admin session or API key. |

`POST /api/auth/login` and `POST /api/setup` are rate limited to 10 requests per minute per client IP address (429 ProblemDetails beyond that). The address is the TCP peer, or the client address a trusted proxy reports in `X-Forwarded-For` when the peer is inside `ForwardedHeaders__KnownNetworks` (compose trusts private ranges, which covers the bundled nginx). Only the last hop is read, so a client cannot choose its own address. Unset means forwarded headers are ignored and all clients behind a proxy share one limit.

### Recovery

Forgot the admin password: start the API once with `Auth__ResetAdmin=true`. It deletes the admin account (API keys and gateways stay), logs a warning and a new setup code; complete setup again, then remove the variable and restart.

## API

| Method and path | Purpose |
| --- | --- |
| `GET /api/setup/status` | Anonymous. `{ "setupRequired": true, "legacyApiKeyConfigured": false }`. `setupRequired` is true until an admin exists; `legacyApiKeyConfigured` is true while `Auth__ApiKey` is set. |
| `POST /api/setup` | Anonymous, rate limited. Body `{ "setupCode": "ABCD-EFGH-JKLM", "username": "admin", "password": "..." }`. Creates the admin, creates an API key named "Claude Code", signs the admin in (sets the cookie) and returns `{ "username": "admin", "apiKey": { ...key, "key": "aigw_..." } }`. 400 `Username must be between 1 and 64 characters.` / `Password must be at least 12 characters.` / `Password must be at most 256 characters.`; 400 `The setup code is not valid.` (after the fifth wrong code: `The setup code is not valid. A new code was written to the API log.`); 409 `Setup is already complete.` |
| `POST /api/auth/login` | Anonymous, rate limited. Body `{ "username", "password" }` (username ignores case and surrounding spaces). 200 `{ "username" }` and the session cookie; 401 `Wrong username or password.` (same for an unknown username); 409 `Complete setup first.` |
| `POST /api/auth/logout` | Session. 204, clears the cookie. |
| `GET /api/auth/me` | Session. 200 `{ "username" }`; 401 without a valid session. |
| `PUT /api/auth/password` | Session. Body `{ "currentPassword", "newPassword" }` (new one 12-256 characters). 204; this session stays signed in, every other session ends. 400 `The current password is wrong.` or an invalid new password. |
| `GET /api/api-keys` | Session. Every key, newest first, revoked ones included: `[{ "id", "name", "prefix", "createdAt", "lastUsedAt", "revokedAt" }]` (`lastUsedAt` and `revokedAt` are `null` when not set). Never the key or its hash. |
| `POST /api/api-keys` | Session. Body `{ "name": "Laptop" }` (1-100 characters). 201 with the key's fields plus `"key": "aigw_..."`, the only time the full key is returned, and a `Location` header. 400 `API key name must not be blank.` / `API key name must be at most 100 characters.` |
| `DELETE /api/api-keys/{id}` | Session. Revokes the key: it stops working at once and stays listed with `revokedAt`. 204, also when it was already revoked; 404 for an unknown id. |
| `GET /api/gateway-configurations` | List gateway configurations. |
| `GET /api/gateway-configurations/{id}` | Get one configuration. |
| `POST /api/gateway-configurations` | Create a configuration. |
| `PUT /api/gateway-configurations/{id}` | Update a configuration. Credentials change per key (`credentials` sets non-blank values, `removeCredentialKeys` deletes keys first), see [Provider types and credentials](#provider-types-and-credentials). |
| `DELETE /api/gateway-configurations/{id}` | Delete a configuration. |
| `PATCH /api/gateway-configurations/{id}/enabled` | Turns one gateway on or off without touching its other settings. Body `{ "enabled": false }`. 200 with the updated configuration; 400 when `enabled` is missing or not a boolean; 404 when the gateway does not exist. |
| `GET /api/gateway-configurations/{id}/status` | Probes the gateway with its own credentials: `reachable`, `unreachable` or `unknown`, plus a short `detail` on failure. An inactive gateway is not probed: `disabled`, with `detail` `turned off for this gateway` or `provider type <type> is disabled in the server configuration` (the provider type reason wins when both apply). A gateway that is marked down is not probed either: `down`, with `detail` `marked down until HH:mm:ss UTC (trip k of n): <last failure reason>` and `checkedAt: null`. |
| `POST /api/gateway-configurations/{id}/health/reset` | Clears the gateway's health record, so a down gateway is used again at once. 204; 404 when the gateway does not exist. See [Gateway health](#gateway-health). |
| `GET /api/gateway-configurations/{id}/models` | Models available with that gateway's stored credentials. |
| `POST /api/gateway-configurations/{id}/compatibility` | Runs three protocol checks with the gateway's stored credentials and model, one after another, each with its own deadline (`GatewayCompatibility__CheckTimeout`, 90 s): `openai-chat` (`{baseUrl}/v1/chat/completions`, `api-key` gateways only, `skipped` for Anthropic types), `anthropic-messages` (`/v1/messages`, not streamed) and `anthropic-stream` (`/v1/messages` streamed, as Claude Code uses it). Each check reports `outcome` (`passed`, `failed`, `skipped`), `httpStatus`, `durationMs` and a short `detail` that never contains a credential. `claudeCode.verdict` is `ready` (an Anthropic gateway whose stream works), `convertible` (an `api-key` gateway whose service streams in the Anthropic format: create a Claude Code copy) or `unsupported`, with a `message` for the user. 404 when the gateway does not exist. |
| `POST /api/gateway-configurations/{id}/claude-code-copy` | Creates an `anthropic-api-key` copy of an `api-key` gateway, named `{name} (Claude Code)`, with the same model, effort, ultra mode, `baseUrl` and `apiKey` (copied server-side), placed last in priority. 201 with the new configuration and a `Location` header; 400 for any other source type; 404 when the gateway does not exist. |
| `GET /api/models/catalog` | Every known model, always 200: `{ "groups": [...], "fetchedAt": "..." }`. One `gateway` group (`source`, `gatewayId`, `gatewayName`, `providerType`, `models`, `error`) per saved gateway in priority order, enabled or not, listed with its stored credentials; `anthropic-subscription` gateways get no group of their own, the trailing `built-in` group (the built-in Claude list) covers them. Gateways are listed in parallel, each with a `ModelCatalog__GatewayTimeout` deadline (10 s); a failure or timeout fills that group's `error` (same credential-free text as the per-gateway models endpoint, or `timed out after 10 s`) with `models: []`. Duplicate ids inside a group are dropped. Cached in memory for `ModelCatalog__CacheDuration` (10 min); `?refresh=true` rebuilds it, and any create, update, delete, enable/disable or Claude Code copy of a gateway clears it. |
| `GET /api/models/{providerType}` | Available models for a provider type. |
| `POST /api/models/{providerType}/preview` | Lists models with credentials that are not saved (the gateway form). Body `{ "credentials": { "baseUrl": "...", "apiKey": "..." }, "gatewayId": null }`. With `gatewayId` that gateway's stored credentials are the base and the non-blank `credentials` override them per key. 200 with the same array as `GET /api/models/{providerType}`. `anthropic-subscription` always answers with the built-in Claude list without calling Anthropic. 400 for an unknown provider type, a gateway of another provider type, or a missing required credential (`Fill in baseUrl and apiKey to list models.`); 404 when `gatewayId` does not exist; 502 with a short credential-free `detail` when the provider fails. |
| `GET /api/provider-types` | Every registered provider type with its server-side flag and its credential fields, in a fixed order (`anthropic-subscription`, `anthropic-api-key`, `api-key`). Each field has `key`, `required`, `secret` (write-only value), `example` and `description`, in display order, e.g. `{ "providerType": "api-key", "enabled": true, "credentials": [{ "key": "baseUrl", "required": true, "secret": false, "example": "https://api.openai.com", "description": "Base URL of the OpenAI-compatible service, without /v1." }, { "key": "apiKey", "required": true, "secret": true, "example": "sk-...", "description": "API key of that service." }] }`. |
| `POST /api/prompts` | Route a prompt through the active gateways in priority order. |
| `GET /api/routing-history?limit=50` | Recent routed prompts, newest first, with every gateway attempt (limit 1-200; omitted or empty means 50). Prompt and response text are not stored. `tokensUsed` is the output tokens; `inputTokens` (cached tokens not included), `cacheReadTokens` and `cacheWriteTokens` are totals over every attempt, `null` when no gateway reported them and in entries recorded before they were tracked. |
| `GET /api/usage?days=7` | Tokens used per gateway and model over the last `days` UTC calendar days, today included (1-90; omitted or empty means 7), see [Token usage](#token-usage). |
| `POST /v1/messages` | Anthropic-compatible Messages API relay (streamed or not), see [Use with Claude Code](#use-with-claude-code). |
| `POST /v1/messages/count_tokens` | Anthropic-compatible token counting, relayed with failover. |
| `GET /api/sessions?limit=50` | Claude Code sessions seen by the relay, newest activity first (limit 1-200). See [Session timeline](#session-timeline). |
| `GET /api/sessions/{sessionKey}/events?after=&limit=500` | One session's events, oldest first (limit 1-1000). `after` (ISO 8601 timestamp) returns only newer events, for polling. |
| `GET /api/events/recent?after=&limit=200` | The latest events across every session, newest first (limit 1-500), each with its `sessionKey`. |
| `GET /healthz` | Liveness check (anonymous). |

In the Development environment the API serves its OpenAPI document at `/openapi/v1.json`.

Sending a prompt directly to the API:

```sh
curl -s http://localhost:8080/api/prompts \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: aigw_<your key>" \
  -d '{ "messages": [ { "role": "user", "content": "Summarize the CAP theorem in two sentences." } ] }'
```

Response (errors are ProblemDetails: 400 invalid conversation, 502 every gateway failed, 503 no active gateway; when gateways exist but all are inactive the `detail` says so, e.g. `No active gateway: 2 gateways are disabled.`):

```json
{
  "content": "...",
  "modelUsed": "claude-sonnet-5-5",
  "tokensUsed": 87,
  "servedByGatewayName": "Home subscription",
  "attempts": 2,
  "historyEntryId": "0193a1b2-7c4e-7d10-9f3a-2b5c8e1d4f60"
}
```

- `servedByGatewayName`: the gateway that answered.
- `attempts`: how many gateways were tried, including the one that answered; above 1 means a failover happened.
- `historyEntryId`: id of the routing history entry recorded for this prompt (the `id` in `GET /api/routing-history`), or `null` when recording it failed.

The manager UI calls the same endpoints with its session cookie instead of a key.

### Token usage

`GET /api/usage?days=7` sums durable daily totals, which are not pruned with the routing history:

```json
{
  "days": 7, "from": "2026-12-19", "to": "2026-12-25",
  "gateways": [
    {
      "gatewayId": "0193a1b2-7c4e-7d10-9f3a-2b5c8e1d4f60", "gatewayName": "8token",
      "requests": 12, "inputTokens": 1000, "cacheReadTokens": 5000, "cacheWriteTokens": 200, "outputTokens": 900,
      "models": [
        { "modelId": "claude-opus-5-5", "requests": 12, "inputTokens": 1000, "cacheReadTokens": 5000, "cacheWriteTokens": 200, "outputTokens": 900 }
      ]
    }
  ]
}
```

- Gateways and models are ordered by total tokens, then name. Gateways without usage are absent; a deleted gateway keeps its usage, a renamed one shows its newest name.
- Tokens count for the gateway and model that used them, including an attempt that was interrupted and taken over. `requests` counts only the calls the gateway finished serving.
- Counts are what the providers report. An interrupted reply usually lacks its output tokens, which providers report at the end. `count_tokens` calls, compatibility checks and failover summaries are not counted.
- Totals are written in the background right after each attempt; a failed write is logged and those tokens are missing from the totals.

## Failover and context summarization

1. The API loads every active gateway configuration (see [Active gateways](#active-gateways)) ordered by priority (1 is highest).
2. It sends the prompt to the first gateway, using that gateway's model, effort level and ultra mode. After a model-level failure it tries the same gateway's fallback models in order, with the same conversation (see [Fallback models](#fallback-models)).
3. If the gateway fails (a gateway-level failure, or every one of its models failed) (an HTTP error, a timeout, missing credentials, an empty reply or an unreachable host), the conversation is rebuilt before it goes to the next gateway. The caller's own system messages always stay first, followed by a system message stating which provider failed:
   - If `Summarization__BaseUrl`, `Summarization__ApiKey` and `Summarization__Model` are all set, an AI summary of the transcript is added as a system message, followed by the latest user message unchanged.
   - Otherwise, or if the summarization call fails, the last 3 non-system messages are kept (heuristic summary).
4. This repeats down the list. The first successful response is returned. If every gateway fails, the API answers 502; the per-gateway failure reasons are in the routing history (`/history` page).

Summarization never blocks failover: if it fails, the heuristic summary is used.

### Fallback models

Each gateway is tried with its primary `modelId` first, then with each of its `fallbackModelIds` in order, and only then the next gateway: G1 primary, G1 fallback 1, G1 fallback 2, then G2 primary. Every (gateway, model) pair is one attempt in the routing history (`attempts[].modelId`, `null` for entries recorded before models were tracked and for gateways no provider handles). What a failure means:

| Failure | Next step |
| --- | --- |
| HTTP 403, 404, 429, 529, or a 400 whose body mentions `model` (any case, e.g. `unknown model`) | Model-level: the same gateway's next model; after its last model, the next gateway. |
| HTTP 401, a network error, a timeout, another 5xx, a stream that dies mid-reply, anything else | Gateway-level: the gateway's remaining models are skipped. |
| Any other HTTP 400, or 413 | The request's own fault: the relay returns it to the client unchanged (prompt routing moves on to the next gateway, as before). |

Prompt routing sees only the provider's error message, not the response body, so its 400s are classified by that message. A model-level failure on a model that is not the gateway's last one is not reported to [gateway health](#gateway-health); a failure on the last model (whatever its kind), a gateway-level failure and every success are reported as usual. In the relay, a mid-stream takeover can move between models of one gateway too.

### Model mappings

The Messages relay normally replaces the `model` a client asks for with the gateway's primary model, so Claude Code's small background Haiku calls would run on it too. A gateway's `modelMappings` give such calls their own model: the first mapping whose `match` is contained in the requested model (ignoring case) wins, and the gateway is tried with that mapping's `modelId` first, then the primary model, then the fallbacks, never the same model twice. With `[{ "match": "haiku", "modelId": "claude-haiku-5-5" }]` a call for `claude-haiku-4-5` runs on `claude-haiku-5-5`.

- Without a match, or when the request names no model, the gateway behaves as if it had no mappings.
- Every gateway applies its own mappings to the client's original `model`, also in a mid-stream takeover, in retry rounds and for `count_tokens`.
- The mapped model fails over like any other model that is not the gateway's last one (see the table above).
- The gateway's effort level is not added to a request sent to the mapped model, because small models may refuse it; an effort the client sent is kept.
- Prompt routing (`POST /api/prompts`, the Playground) has no client-requested model, so mappings do not apply there.

## Use with Claude Code

The API also speaks the Anthropic Messages API (`POST /v1/messages` and `POST /v1/messages/count_tokens`, outside `/api`), so Claude Code can use the gateway as its Anthropic endpoint:

```sh
export ANTHROPIC_BASE_URL=http://<gateway-host>:<web port>   # the web UI's origin, e.g. http://localhost:3000; it proxies /v1 to the API
export ANTHROPIC_API_KEY=aigw_...                            # a managed API key (setup shows the first one; more on the Keys page)
claude
```

PowerShell: `$env:ANTHROPIC_BASE_URL = "http://<gateway-host>:<web port>"` and `$env:ANTHROPIC_API_KEY = "aigw_..."`. The API's own port (`API_HOST_PORT`, 8080) works as the base URL too. The key is sent as `x-api-key` and checked like `X-Api-Key` on `/api`.

How a call is relayed:

- Claude Code sends the whole conversation (tool calls and results included) on every turn. The gateway forwards the request body unchanged to the active Anthropic gateways (`anthropic-subscription` and `anthropic-api-key`, mixed freely; see [Active gateways](#active-gateways)) in priority order, except that `model` becomes the model of the attempt (the gateway's primary model, then its [fallback models](#fallback-models)) and, when the request sets no `output_config.effort`, the gateway's effort level is added. Each gateway authenticates with its own credential (subscription OAuth token or Anthropic API key); the client's key is never forwarded. `anthropic-version` and `anthropic-beta` are passed through (the OAuth beta is added for subscription gateways and removed for API-key gateways).
- **Failover before the reply starts**: on a network error, a timeout (`MessagesRelay__FirstEventTimeoutSeconds` for streamed calls, `MessagesRelay__CompleteReplyTimeoutSeconds` for non-streamed ones) or HTTP 401, 403, 404, 408, 409, 429, 5xx or 529, the same request goes to the next gateway; HTTP 403, 404, 429, 529 and a 400 mentioning the model first go to the same gateway's next fallback model, if it has one. Other HTTP 400s and 413 describe the request itself and are returned to the client unchanged.
- **Mid-stream takeover**: if a gateway dies while streaming (connection lost, an upstream `error` event, no event for `MessagesRelay__StreamIdleTimeoutSeconds`), the client's stream stays open and the next gateway continues the same reply. It receives the conversation plus the content already delivered and an instruction to continue where it stopped; the client sees one message with one `message_start` and one `message_stop`, and text interrupted mid-sentence continues in the same block. If the gateway had already sent its final `message_delta` (only `message_stop` was missing), the reply is complete and is ended right there with that gateway's stop reason. If a tool call had already been delivered, the message is ended right there with `stop_reason: "tool_use"` (Claude Code runs the tool and sends the next turn normally).
- **Retry rounds**: when every gateway failed, the relay waits and tries them all again (see [Retry rounds](#retry-rounds)) instead of giving up.
- Errors produced by the gateway itself use Anthropic's error shape: 503 `api_error` when no active Anthropic gateway exists (the message says how many Anthropic gateways are disabled, if any), 529 `overloaded_error` (naming each gateway and why it failed) when the retry rounds run out. If every gateway fails after the stream started, the stream ends with an `error` event.
- Every `/v1/messages` call gets a routing history entry (no prompt or response content; its `id` is also the call's `requestId` in the session timeline). `count_tokens` calls are recorded in neither; only their effect on gateway health is kept.

Limits:

- Only `anthropic-subscription` and `anthropic-api-key` gateways are used; `api-key` (OpenAI-compatible) gateways are skipped.
- An `anthropic-api-key` gateway with a `baseUrl` credential relays to that Anthropic-compatible service instead of Anthropic. To find out whether a saved gateway can serve Claude Code, run `POST /api/gateway-configurations/{id}/compatibility`; if an `api-key` gateway's service also speaks the Anthropic streaming format (verdict `convertible`), `POST /api/gateway-configurations/{id}/claude-code-copy` creates the `anthropic-api-key` copy the relay can use.
- Anthropic accepts a subscription OAuth token only on Claude Code's own requests; the relay forwards those untouched, so they work, but the compatibility checks and the Playground send their own requests and get a bare HTTP 429 `rate_limit_error` (no `anthropic-ratelimit-unified-*` headers, which a real usage limit carries). The checks report that case as verdict `claude-code-only`, with the last time the gateway served a request from the routing history.
- Request bodies up to 32 MB are accepted (Anthropic's own limit).
- The gateway's configured model replaces the model Claude Code asks for.
- While the relay waits between retry rounds a streamed call receives only `ping` events; Claude Code shows no progress until a gateway answers.
- Text streams live, but thinking blocks and tool calls are delivered whole once each one is complete (so an interruption never leaves half a tool call or a thinking block without its signature). Claude Code therefore shows them in one piece instead of token by token.
- A continuation is a new request to another model: the wording after the interruption point can differ from what the first gateway would have written.

### Retry rounds

A round tries every active gateway that is not marked down, in priority order, with the failover and mid-stream takeover above. A round that succeeds ends the call. After a round in which every gateway failed the relay waits `MessagesRelay__RetryDelays` (2 s, 5 s, 15 s, 30 s, then 30 s forever) and starts another round. When every active gateway is marked down it waits until the first one comes back (at most the next retry delay) and checks again. A gateway that was switched off is never retried. A client that disconnects stops the loop at once.

- **Streamed calls** (`"stream": true`, what Claude Code sends) keep retrying without limit by default (`MessagesRelay__StreamMaxRetryDuration`). The first round answers exactly as without retries, so a first-round 400 or 413 still comes back as that HTTP status. Once the first round has failed without anything sent to the client, the relay answers HTTP 200 `text/event-stream` and sends a `ping` event (`{"type":"ping"}`) right away and every 10 seconds while it waits, so the client keeps the connection open. The reply then streams normally from whichever gateway answers. When the maximum duration is reached the stream ends with an `error` event `{"type":"error","error":{"type":"overloaded_error","message":"Gave up after retrying for 00:30:00. All Anthropic gateways failed: ..."}}`; a 400 or 413 in a later round ends it with an `error` event carrying the gateway's own error. If a reply had already started, the takeover rules above apply across rounds.
- **Non-streamed calls** (`"stream": false`, `count_tokens`) retry for at most `MessagesRelay__NonStreamMaxRetryDuration` (5 minutes), then answer 529 `overloaded_error` as when every gateway failed.
- `POST /api/prompts` (the Playground) does not loop: it makes one pass over the gateways that are not down and reports each outcome to the gateway health. When every active gateway is down it answers 503 with the time the first one comes back.

### New upstream session after 502s

After `Gateways__Health__NewSessionAfter502` (3) HTTP 502 answers in a row from one gateway, the relay starts a new upstream session with it: the next requests to that gateway go over new connections (a new connection pool per session generation). For `anthropic-api-key` gateways the relay also replaces the session id inside the request's `metadata.user_id` (Claude Code sends `..._session_<uuid>`) with a new UUID that is the same for every request of that Claude Code session, gateway and generation, so the upstream service sees a new session. `anthropic-subscription` requests are never changed. Until the first new session (generation 0) the body is forwarded untouched. The body is never logged.

### Session timeline

The relay records what happens to each Claude Code call in the `RelayEvents` table, grouped by session. The session key is the `x-claude-code-session-id` request header, else the UUID after `session_` in the body's `metadata.user_id`, else `unknown` (prompt routing's own health events are filed under `unknown` too). Each relay call has its own `requestId`.

Event kinds:

| `kind` | When |
| --- | --- |
| `request-started` | A `/v1/messages` call arrived (with `model` and `promptPreview`). |
| `attempt-failed` | One gateway failed (`detail` is the reason, `model` the model it was asked for). |
| `gateway-switched` | The relay moved to the next gateway before the reply started (`detail` `from -> to`, `model` the new attempt's model). Moving to a gateway's next fallback model records no switch: the `attempt-failed` event and the `model` of the following events show it. |
| `takeover` | A gateway died mid-reply and the next one continues it (`detail` says after how many content blocks). |
| `retry-wait` | A round failed and the relay waits before the next one. |
| `request-completed` | The reply finished (`gatewayName`, `inputTokens`, `outputTokens`, stop reason and duration in `detail`). |
| `request-failed` | The call ended without a reply (`detail` is the reason, also when the client disconnected). |
| `gateway-down` | A gateway was marked down. |
| `gateway-up` | First success of a gateway after it was marked down. |
| `gateway-parked` | A gateway was switched off: it failed again after being marked down `maxTrips` times. |
| `new-session` | The relay opened a new upstream session to a gateway after repeated 502s. |

Each event (`RelayEventResponse`) has `id`, `sessionKey`, `requestId`, `occurredAt`, `kind`, `gatewayId`, `gatewayName`, `detail` (at most 500 characters, never a credential), `model`, `inputTokens`, `outputTokens` and `promptPreview` (fields that do not apply are `null`). `sessionKey` lets a feed of recent events link to the session. A session (`GET /api/sessions`) has `sessionKey`, `firstSeenAt`, `lastActivityAt`, `requests`, `failedRequests`, `switches`, `takeovers`, `lastGatewayName` and `lastPromptPreview`.

`promptPreview` is the first 200 characters of the last user text of the request (Claude Code's `<system-reminder>` blocks skipped, whitespace collapsed). It is stored in the database only, never logged; set `Sessions__StorePromptPreview=false` to store none. Events are written in the background through a bounded in-memory queue, so recording never slows a call down; if the queue is full the oldest events are dropped with a warning in the log. Events older than `Sessions__RetentionDays` (30) are deleted every hour.

## Security notes

- **Login and keys**: the manager UI needs the admin login; API clients need a managed API key (see [Authentication](#authentication)). Passwords are stored as PBKDF2 hashes (ASP.NET Core Identity's password hasher), API keys as SHA-256 hashes; neither is ever logged (a key's prefix is). API keys cannot create or revoke keys. Revoke a key you no longer use, and remove the legacy `GATEWAY_API_KEY` / `Auth__ApiKey` once your clients use managed keys.
- **First-run setup**: until setup is done, whoever enters the setup code becomes the admin. The code is only in the API log, but finish setup right after the first start, before the UI is reachable by others.
- **Exposure**: this is still built for a home network. Keep the stack on a trusted LAN or behind a VPN, and use HTTPS (a TLS-terminating reverse proxy) if the UI is reached over anything but localhost, so the session cookie and API keys are not sent in clear text. Do not expose ports 3000, 8080 or 5432 to the internet.
- **Stored credentials** (OAuth tokens, provider API keys) are encrypted with ASP.NET Data Protection before they are written to PostgreSQL. The key ring lives in `DataProtection__KeysPath` (the `dpkeys` volume). Back it up together with the database. If the keys are lost, the stored credentials cannot be decrypted (and every admin session ends).
- **Database password**: the compose defaults (`aigateway_dev`) are for development. Change them, and do not publish port 5432, on anything shared.
- Never commit `.env` or any file that contains real keys.
