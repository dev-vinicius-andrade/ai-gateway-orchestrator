# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Primary user (inferred — init interview timed out, user AFK): Vinicius, a software engineer with a home lab, managing his own AI gateway routing from a desktop browser. Job: decide which AI provider handles prompts and in what order, without editing config files or redeploying.

## Product Purpose

Manager UI for the AI Gateway Orchestrator backend: register AI gateways (Anthropic subscription, generic API-key providers), order them by priority (1 = highest, N = lowest), pick the model, effort level and ultra mode per gateway. The backend routes prompts through gateways in that order, failing over with context summarization. The UI also shows each gateway's probed status, the routing history (which gateway served each prompt and which attempts failed), and a playground to send a test prompt through the chain. Success: changing routing takes seconds and is obviously correct on screen.

## Positioning

Personal homelab control plane over the user's own provider subscriptions and keys — local-first (docker-compose; PostgreSQL on the home Proxmox cluster). Neighboring products are hosted LLM routers; this one is private, self-hosted, and single-tenant.

## Operating Context

Served by the .NET 11 API (port 8080 in docker-compose; Vite dev proxy in development). Desktop browser, dark-first developer-tool aesthetic. The user is the operator and the only admin.

## Capabilities and Constraints

- Gateway CRUD; priority reorder (integer ≥ 1); effort levels low/medium/high/max; ultra mode flag.
- Model listing: the edit form lists models with that gateway's own stored credentials, falling back to the provider-type list, then to manual entry.
- Pages: Dashboard, Gateways (list, create, edit), History (GET /api/routing-history), Playground (POST /api/prompts).
- Playground answer meta: "served by <gateway> · <model> · <tokens> tokens"; when more than one gateway was tried, a warning "Failover" badge and a "See attempts" link to /history?entry=<id> (link omitted when the entry was not recorded; older backends without these fields show the short meta only).
- History deep link: /history?entry=<id> expands that entry, scrolls it into view and focuses its toggle (or the row when it has no attempts to expand), once per visit; an unknown id is ignored.
- Unknown addresses show a "Page not found" empty state inside the shell with a "Go to dashboard" action.
- Contract facts the UI must preserve: credential values are write-only (API never returns them, only their names in credentialKeys and the non-secret baseUrl); PUT changes credentials per key (non-blank values set or replace, blank values and an omitted or empty map keep the stored ones, removeCredentialKeys deletes keys), and required keys per provider type (declared by GET /api/provider-types) must stay filled in; providerType is create-only (PUT has no field), and older rows may carry a provider type the UI does not know — it is shown as-is.
- Expected credential keys: anthropic-subscription reads oauthAccessToken; anthropic-api-key reads apiKey and an optional baseUrl (an Anthropic-compatible service instead of Anthropic); api-key reads baseUrl and apiKey. Other keys are saved but warned about.
- Status comes from GET /api/gateway-configurations/{id}/status, which probes the provider with that gateway's credentials: reachable / unreachable / unknown, with a short safe detail when not reachable; an inactive gateway answers disabled and a gateway marked down by the health breaker answers down (not probed).
- Resilience (backend, see README "Gateway health" and "Retry rounds"): a gateway that keeps failing is marked down for a cooldown (1, 5, 15 min); after maxTrips (= number of cooldowns, 3 by default) it is switched off until the user turns it on again. Each configuration carries health { state up|down|trial, downUntil, consecutiveFailures, tripCount, maxTrips, lastFailureAt, lastFailureReason, lastSuccessAt }; POST /api/gateway-configurations/{id}/health/reset brings it back. The Claude Code relay retries rounds until a gateway answers (streamed calls keep the stream open with pings). Every relay event is on a per-session timeline (GET /api/sessions, /api/sessions/{sessionKey}/events, /api/events/recent); every event carries its sessionKey.
- ASSUMPTION (unconfirmed): single user, no auth in front — homelab network exposure only.

## Evidence on Hand

- Frozen API contract: src/AiGatewayOrchestrator.Application/DTOs + web/src/api/types.ts; OpenAPI at /openapi/v1.json when the API runs.
- No marketing content, testimonials, logo or brand assets; the name is descriptive. Nothing may be fabricated.

## Product Principles

1. Precision over decoration — an operator tool (Operate mode): scanability, consistency and correctness outrank expression; brand lives in precise details.
2. Safety on dangerous paths — write-only credentials, deletes and reorder fan-outs make their consequences explicit before acting.
3. The priority order is the mental model — show it unambiguously everywhere, in mono, always deterministic.
4. Calm technical aesthetic — dark-first tokens, one accent, mono for machine values; no ornament that carries no information.

## Accessibility & Inclusion

ASSUMPTION (unconfirmed — user AFK): WCAG AA contrast and full keyboard operability are the bar, from a 375px phone width up. Confirm dialogs (delete, discard changes) trap focus and cancel on Escape. Unsaved gateway form changes are guarded against reload / tab close (beforeunload) and against in-app navigation (data router + useBlocker: a "Discard changes?" dialog with Keep editing as the default); no prompt when nothing changed or on the redirect after a successful save.
