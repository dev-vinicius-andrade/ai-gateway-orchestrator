# AI Gateway Orchestrator

A self-hosted gateway that routes prompts to several AI providers in a configured priority order. If the gateway with the highest priority fails, the request goes to the next one, along with a summary of the conversation so far. Provider subscriptions and API keys are stored in one place, and a web manager UI sets the order, model, effort level and ultra mode for each gateway.

It is meant for a single operator on a home network.

## Architecture

- **API** (`src/`, .NET 11): Domain, Application (routing engine, context summarizer), Infrastructure (EF Core + Npgsql, provider adapters) and Api (controllers, `Program.cs`) layers. It applies EF Core migrations itself at startup.
- **Database**: PostgreSQL 16.
- **Manager UI** (`web/`, React 19 + Vite + TypeScript). In Docker, nginx serves the built UI and proxies `/api/*` to the API, adding the `X-Api-Key` header. The browser never holds the key.

```
browser --> web (nginx :80, host :3000) --/api/* + X-Api-Key--> api (:8080) --> postgres (:5432)
                                                                   |
                                                                   +--> AI providers
```

## Quick start (Docker Compose)

Requirements: Docker with Compose v2.

```sh
# Optional: set a real key (otherwise the development fallback "dev-local-key" is used)
echo "GATEWAY_API_KEY=$(openssl rand -hex 32)" > .env

docker compose up --build
```

- Manager UI: http://localhost:3000
- API: http://localhost:8080 (every `/api/*` call needs the `X-Api-Key` header; `GET /healthz` does not)
- PostgreSQL: localhost:5432 (user/password/db `aigateway` / `aigateway_dev` / `aigateway`)

Ports already taken on your machine? Override the host side with `POSTGRES_HOST_PORT`, `API_HOST_PORT` and `WEB_HOST_PORT` (defaults 5432, 8080, 3000).

Podman works too (tested with podman-compose 1.6 in WSL):

```sh
POSTGRES_HOST_PORT=15432 API_HOST_PORT=18080 WEB_HOST_PORT=13000 podman-compose -p aigw up -d --build
```

The UI is then at http://localhost:13000. nginx reads the container DNS resolver from `/etc/resolv.conf` at start, so the `/api` proxy works under both Docker and Podman.

Named volumes: `pgdata` (database) and `dpkeys` (Data Protection key ring, which is needed to decrypt stored credentials). Do not delete `dpkeys` unless you are prepared to enter every gateway credential again.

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

When running the API outside Docker, set at least `Auth__ApiKey` and `DataProtection__KeysPath` (any writable directory that persists between runs).

Frontend (`web/`):

```sh
cd web
npm install
npm run dev        # Vite dev server; proxies /api to http://localhost:8080
npm run build
npm test           # vitest + @testing-library/react
npx vitest run src/pages/DashboardPage.test.tsx               # one test file
```

The Vite dev proxy adds `X-Api-Key` to proxied `/api` requests when `GATEWAY_API_KEY` is set in the shell or in `web/.env.local`. The variable has no `VITE_` prefix, so it is never bundled into client code.

```sh
GATEWAY_API_KEY=dev-local-key npm run dev
```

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
| `GATEWAY_API_KEY` | compose, `web`, Vite dev proxy | `dev-local-key` | Shared API key. Compose passes it to the API as `Auth__ApiKey` and to nginx, which injects it as `X-Api-Key`. |
| `Auth__ApiKey` | API | `${GATEWAY_API_KEY}` | Value required in the `X-Api-Key` header on every `/api/*` request. |
| `DataProtection__KeysPath` | API | `/keys` (volume `dpkeys`) | Directory for the ASP.NET Data Protection key ring used to encrypt stored credentials. Must be persistent. |
| `ConnectionStrings__GatewayDb` | API | `Host=postgres;Port=5432;Database=aigateway;Username=aigateway;Password=aigateway_dev` | PostgreSQL connection string. |
| `Summarization__BaseUrl` | API | empty | Optional. Base URL of an OpenAI-compatible endpoint used to summarize context on failover. |
| `Summarization__ApiKey` | API | empty | Optional. API key for the summarization endpoint. |
| `Summarization__Model` | API | empty | Optional. Model used for summarization. |
| `ApiKeyGateway__BaseUrl` | API | `https://api.openai.com` | Default OpenAI-compatible service, used only by `GET /api/models/api-key` (model list on the create form). |
| `ApiKeyGateway__ApiKey` | API | empty | API key for that listing. Without it the create form falls back to manual model entry. |
| `RoutingHistory__MaxEntries` | API | `1000` | Number of routing history entries kept; older ones are deleted. |
| `AnthropicGateway__BaseUrl` | API | `https://api.anthropic.com` | Base URL of the Anthropic API used by every `anthropic-subscription` gateway and every `anthropic-api-key` gateway without its own `baseUrl` credential (prompts, model listing and the `/v1/messages` relay). Point it at a fake server for smoke tests. |
| `GatewayCompatibility__CheckTimeout` | API | `00:00:30` | Deadline of each compatibility check (`POST /api/gateway-configurations/{id}/compatibility`); the three checks run one after another. |
| `MessagesRelay__FirstEventTimeoutSeconds` | API | `60` | `/v1/messages` relay: seconds a gateway may take to send response headers and the first event of a streamed reply before the relay fails over. |
| `MessagesRelay__CompleteReplyTimeoutSeconds` | API | `600` | `/v1/messages` relay: seconds a non-streamed call (`"stream": false`, `count_tokens`) may take for the whole reply before the relay fails over. |
| `MessagesRelay__StreamIdleTimeoutSeconds` | API | `120` | `/v1/messages` relay: longest silence, in seconds, between two events of a streamed reply (`ping` events count) before the gateway is treated as dead. |
| `ModelCatalog__GatewayTimeout` | API | `00:00:10` | Deadline of each gateway's model listing in `GET /api/models/catalog`. |
| `ModelCatalog__CacheDuration` | API | `00:10:00` | How long `GET /api/models/catalog` serves its in-memory copy. |
| `Gateways__EnabledProviderTypes` | API | empty | Comma-separated provider types the server may use, e.g. `anthropic-api-key,api-key` (case-insensitive, spaces ignored). Empty or unset enables every type. Gateways of a type left out stay stored and editable but are inactive (see [Active gateways](#active-gateways)). A name that is not a known provider type stops the API at startup with a message listing the known types. |

The compose file reads all of these from the shell or from a `.env` file next to `docker-compose.yml`. Keep `.env` out of version control.

## Provider types and credentials

A gateway configuration has a `providerType`, which is set when it is created, must be one of the types below and cannot be changed later, and a credentials map. Name (max 256 characters), provider type (128) and model id (256) must not be blank; invalid input returns 400. Gateways with the same priority are tried oldest first. Each gateway has an `enabled` switch (default `true`; optional on create and update, where omitting it keeps the stored value).

Credentials are write-only: the API never returns their values. Every configuration response carries `credentialKeys` (the names of the stored credentials: the provider type's declared keys in display order, then any other key alphabetically) and `baseUrl` (the stored `baseUrl` credential, an address rather than a secret, or `null`). Each provider type declares its credential fields (listed by `GET /api/provider-types`); after a create or update every required key must have a non-blank value, otherwise the API returns 400 `Missing required credential '<key>' for provider type '<type>'.` Keys the provider type does not declare are allowed and stored. On update (`PUT`) credentials change per key: an entry with a non-blank value sets or replaces that key, a blank value keeps the stored one, and an omitted or empty `credentials` map keeps everything; the optional `removeCredentialKeys` array deletes keys and is applied before `credentials`. Removing a required key without setting it again returns 400.

| `providerType` | Credential keys | Behaviour |
| --- | --- | --- |
| `anthropic-subscription` | `oauthAccessToken` (required) | Calls `https://api.anthropic.com/v1/messages` (base URL: `AnthropicGateway__BaseUrl`) with the token as a Bearer token. Models are listed from `https://api.anthropic.com/v1/models` with the gateway's own token; without a token the fixed list (Claude Fable 5.2, Opus 5.5, Sonnet 5.5, Haiku 5.5) is shown. Effort is passed through as `low`/`medium`/`high`/`max`. |
| `anthropic-api-key` | `apiKey` (required), `baseUrl` (optional) | Same as `anthropic-subscription`, but authenticates with an Anthropic API key (pay per token, e.g. company billing) sent as `x-api-key`, without the OAuth beta. With a `baseUrl` (absolute http(s) URL) it calls an Anthropic-compatible service instead, at `{baseUrl}/v1/messages` and `{baseUrl}/v1/models` (prompts, model listing and the `/v1/messages` relay), and sends the key both as `x-api-key` and as `Authorization: Bearer`, since such services differ on which one they read. An invalid `baseUrl` makes every call to that gateway fail without sending anything. `anthropic-subscription` ignores `baseUrl`: subscription tokens only ever go to Anthropic. |
| `api-key` | `baseUrl` (required), `apiKey` (required) | Calls `{baseUrl}/v1/chat/completions` on any OpenAI-compatible service with the key as a Bearer token. Models come from `{baseUrl}/v1/models` of that gateway; `ApiKeyGateway__BaseUrl` is only used when listing by provider type, before a gateway exists. Effort `max` is sent as `high`. |

### Active gateways

A gateway is **active** when its own `enabled` switch is on **and** its provider type is enabled by `Gateways__EnabledProviderTypes`. Only active gateways are used by prompt routing (`POST /api/prompts`), the Claude Code relay (`POST /v1/messages` and `count_tokens`) and the status probe; inactive ones never appear in the routing history attempts. Compatibility checks run on any gateway, so a gateway can be checked before it is turned on. Every configuration response carries both flags: `enabled` (the gateway's switch) and `providerTypeEnabled` (the server configuration).

While a provider type is disabled by the server configuration, its gateways cannot be switched on: create, update and `PATCH .../enabled` return 400 for `enabled: true` on a gateway that is off. New gateways (and Claude Code copies) of that type start switched off. Switching off is always allowed, and a gateway that was already on keeps its stored switch (it is still inactive).

## API

All `/api/*` endpoints require `X-Api-Key: <Auth:ApiKey>`. `GET /healthz` does not.

| Method and path | Purpose |
| --- | --- |
| `GET /api/gateway-configurations` | List gateway configurations. |
| `GET /api/gateway-configurations/{id}` | Get one configuration. |
| `POST /api/gateway-configurations` | Create a configuration. |
| `PUT /api/gateway-configurations/{id}` | Update a configuration. Credentials change per key (`credentials` sets non-blank values, `removeCredentialKeys` deletes keys first), see [Provider types and credentials](#provider-types-and-credentials). |
| `DELETE /api/gateway-configurations/{id}` | Delete a configuration. |
| `PATCH /api/gateway-configurations/{id}/enabled` | Turns one gateway on or off without touching its other settings. Body `{ "enabled": false }`. 200 with the updated configuration; 400 when `enabled` is missing or not a boolean; 404 when the gateway does not exist. |
| `GET /api/gateway-configurations/{id}/status` | Probes the gateway with its own credentials: `reachable`, `unreachable` or `unknown`, plus a short `detail` on failure. An inactive gateway is not probed: `disabled`, with `detail` `turned off for this gateway` or `provider type <type> is disabled in the server configuration` (the provider type reason wins when both apply). |
| `GET /api/gateway-configurations/{id}/models` | Models available with that gateway's stored credentials. |
| `POST /api/gateway-configurations/{id}/compatibility` | Runs three protocol checks with the gateway's stored credentials and model, one after another, each with its own deadline (`GatewayCompatibility__CheckTimeout`, 30 s): `openai-chat` (`{baseUrl}/v1/chat/completions`, `api-key` gateways only, `skipped` for Anthropic types), `anthropic-messages` (`/v1/messages`, not streamed) and `anthropic-stream` (`/v1/messages` streamed, as Claude Code uses it). Each check reports `outcome` (`passed`, `failed`, `skipped`), `httpStatus`, `durationMs` and a short `detail` that never contains a credential. `claudeCode.verdict` is `ready` (an Anthropic gateway whose stream works), `convertible` (an `api-key` gateway whose service streams in the Anthropic format: create a Claude Code copy) or `unsupported`, with a `message` for the user. 404 when the gateway does not exist. |
| `POST /api/gateway-configurations/{id}/claude-code-copy` | Creates an `anthropic-api-key` copy of an `api-key` gateway, named `{name} (Claude Code)`, with the same model, effort, ultra mode, `baseUrl` and `apiKey` (copied server-side), placed last in priority. 201 with the new configuration and a `Location` header; 400 for any other source type; 404 when the gateway does not exist. |
| `GET /api/models/catalog` | Every known model, always 200: `{ "groups": [...], "fetchedAt": "..." }`. One `gateway` group (`source`, `gatewayId`, `gatewayName`, `providerType`, `models`, `error`) per saved gateway in priority order, enabled or not, listed with its stored credentials; `anthropic-subscription` gateways get no group of their own, the trailing `built-in` group (the built-in Claude list) covers them. Gateways are listed in parallel, each with a `ModelCatalog__GatewayTimeout` deadline (10 s); a failure or timeout fills that group's `error` (same credential-free text as the per-gateway models endpoint, or `timed out after 10 s`) with `models: []`. Duplicate ids inside a group are dropped. Cached in memory for `ModelCatalog__CacheDuration` (10 min); `?refresh=true` rebuilds it, and any create, update, delete, enable/disable or Claude Code copy of a gateway clears it. |
| `GET /api/models/{providerType}` | Available models for a provider type. |
| `POST /api/models/{providerType}/preview` | Lists models with credentials that are not saved (the gateway form). Body `{ "credentials": { "baseUrl": "...", "apiKey": "..." }, "gatewayId": null }`. With `gatewayId` that gateway's stored credentials are the base and the non-blank `credentials` override them per key. 200 with the same array as `GET /api/models/{providerType}`. `anthropic-subscription` always answers with the built-in Claude list without calling Anthropic. 400 for an unknown provider type, a gateway of another provider type, or a missing required credential (`Fill in baseUrl and apiKey to list models.`); 404 when `gatewayId` does not exist; 502 with a short credential-free `detail` when the provider fails. |
| `GET /api/provider-types` | Every registered provider type with its server-side flag and its credential fields, in a fixed order (`anthropic-subscription`, `anthropic-api-key`, `api-key`). Each field has `key`, `required`, `secret` (write-only value), `example` and `description`, in display order, e.g. `{ "providerType": "api-key", "enabled": true, "credentials": [{ "key": "baseUrl", "required": true, "secret": false, "example": "https://api.openai.com", "description": "Base URL of the OpenAI-compatible service, without /v1." }, { "key": "apiKey", "required": true, "secret": true, "example": "sk-...", "description": "API key of that service." }] }`. |
| `POST /api/prompts` | Route a prompt through the active gateways in priority order. |
| `GET /api/routing-history?limit=50` | Recent routed prompts, newest first, with every gateway attempt (limit 1-200; omitted or empty means 50). Prompt and response text are not stored. |
| `POST /v1/messages` | Anthropic-compatible Messages API relay (streamed or not), see [Use with Claude Code](#use-with-claude-code). |
| `POST /v1/messages/count_tokens` | Anthropic-compatible token counting, relayed with failover. |
| `GET /healthz` | Liveness check (anonymous). |

In the Development environment the API serves its OpenAPI document at `/openapi/v1.json`.

Sending a prompt directly to the API:

```sh
curl -s http://localhost:8080/api/prompts \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: dev-local-key" \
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

Through the web container (`http://localhost:3000/api/prompts`) the header is not needed, because nginx adds it.

## Failover and context summarization

1. The API loads every active gateway configuration (see [Active gateways](#active-gateways)) ordered by priority (1 is highest).
2. It sends the prompt to the first gateway, using that gateway's model, effort level and ultra mode.
3. If the call fails (an HTTP error, a timeout, missing credentials, an empty reply or an unreachable host), the conversation is rebuilt before it goes to the next gateway. The caller's own system messages always stay first, followed by a system message stating which provider failed:
   - If `Summarization__BaseUrl`, `Summarization__ApiKey` and `Summarization__Model` are all set, an AI summary of the transcript is added as a system message, followed by the latest user message unchanged.
   - Otherwise, or if the summarization call fails, the last 3 non-system messages are kept (heuristic summary).
4. This repeats down the list. The first successful response is returned. If every gateway fails, the API answers 502; the per-gateway failure reasons are in the routing history (`/history` page).

Summarization never blocks failover: if it fails, the heuristic summary is used.

## Use with Claude Code

The API also speaks the Anthropic Messages API (`POST /v1/messages` and `POST /v1/messages/count_tokens`, outside `/api`), so Claude Code can use the gateway as its Anthropic endpoint:

```sh
export ANTHROPIC_BASE_URL=http://<gateway-host>:8080   # the API port (API_HOST_PORT), not the UI port
export ANTHROPIC_API_KEY=<the gateway's Auth__ApiKey>  # sent as x-api-key, checked like X-Api-Key on /api
claude
```

How a call is relayed:

- Claude Code sends the whole conversation (tool calls and results included) on every turn. The gateway forwards the request body unchanged to the active Anthropic gateways (`anthropic-subscription` and `anthropic-api-key`, mixed freely; see [Active gateways](#active-gateways)) in priority order, except that `model` becomes the gateway's configured model and, when the request sets no `output_config.effort`, the gateway's effort level is added. Each gateway authenticates with its own credential (subscription OAuth token or Anthropic API key); the client's key is never forwarded. `anthropic-version` and `anthropic-beta` are passed through (the OAuth beta is added for subscription gateways and removed for API-key gateways).
- **Failover before the reply starts**: on a network error, a timeout (`MessagesRelay__FirstEventTimeoutSeconds` for streamed calls, `MessagesRelay__CompleteReplyTimeoutSeconds` for non-streamed ones) or HTTP 401, 403, 404, 408, 409, 429, 5xx or 529, the same request goes to the next gateway. HTTP 400 and 413 describe the request itself and are returned to the client unchanged.
- **Mid-stream takeover**: if a gateway dies while streaming (connection lost, an upstream `error` event, no event for `MessagesRelay__StreamIdleTimeoutSeconds`), the client's stream stays open and the next gateway continues the same reply. It receives the conversation plus the content already delivered and an instruction to continue where it stopped; the client sees one message with one `message_start` and one `message_stop`, and text interrupted mid-sentence continues in the same block. If the gateway had already sent its final `message_delta` (only `message_stop` was missing), the reply is complete and is ended right there with that gateway's stop reason. If a tool call had already been delivered, the message is ended right there with `stop_reason: "tool_use"` (Claude Code runs the tool and sends the next turn normally).
- Errors produced by the gateway itself use Anthropic's error shape: 503 `api_error` when no active Anthropic gateway exists (the message says how many Anthropic gateways are disabled, if any), 529 `overloaded_error` (naming each gateway and why it failed) when every gateway failed. If every gateway fails after the stream started, the stream ends with an `error` event.
- Every `/v1/messages` call gets a routing history entry (no prompt or response content). `count_tokens` calls are not recorded.

Limits:

- Only `anthropic-subscription` and `anthropic-api-key` gateways are used; `api-key` (OpenAI-compatible) gateways are skipped.
- An `anthropic-api-key` gateway with a `baseUrl` credential relays to that Anthropic-compatible service instead of Anthropic. To find out whether a saved gateway can serve Claude Code, run `POST /api/gateway-configurations/{id}/compatibility`; if an `api-key` gateway's service also speaks the Anthropic streaming format (verdict `convertible`), `POST /api/gateway-configurations/{id}/claude-code-copy` creates the `anthropic-api-key` copy the relay can use.
- Anthropic accepts a subscription OAuth token only on Claude Code's own requests; the relay forwards those untouched, so they work, but the compatibility checks and the Playground send their own requests and get a bare HTTP 429 `rate_limit_error` (no `anthropic-ratelimit-unified-*` headers, which a real usage limit carries). The checks report that case as verdict `claude-code-only`, with the last time the gateway served a request from the routing history.
- Request bodies up to 32 MB are accepted (Anthropic's own limit).
- The gateway's configured model replaces the model Claude Code asks for.
- Text streams live, but thinking blocks and tool calls are delivered whole once each one is complete (so an interruption never leaves half a tool call or a thinking block without its signature). Claude Code therefore shows them in one piece instead of token by token.
- A continuation is a new request to another model: the wording after the interruption point can differ from what the first gateway would have written.

## Security notes

- **API key**: every `/api/*` and `/v1/messages*` request must carry `X-Api-Key` (header names are case-insensitive, so Claude Code's `x-api-key` works). Set `GATEWAY_API_KEY` to a long random value. `dev-local-key` is only a development fallback. The browser never sees the key: nginx (Docker) or the Vite dev proxy (development) adds it.
- **The UI itself has no login.** Anyone who can reach port 3000 can use the API through the proxy. Keep the stack on a trusted LAN or behind a VPN or an authenticating reverse proxy. Do not expose ports 3000, 8080 or 5432 to the internet.
- **Stored credentials** (OAuth tokens, provider API keys) are encrypted with ASP.NET Data Protection before they are written to PostgreSQL. The key ring lives in `DataProtection__KeysPath` (the `dpkeys` volume). Back it up together with the database. If the keys are lost, the stored credentials cannot be decrypted.
- **Database password**: the compose defaults (`aigateway_dev`) are for development. Change them, and do not publish port 5432, on anything shared.
- Never commit `.env` or any file that contains real keys.
