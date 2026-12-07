# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Primary user (inferred — init interview timed out, user AFK): Vinicius, a software engineer with a home lab, managing his own AI gateway routing from a desktop browser. Job: decide which AI provider handles prompts and in what order, without editing config files or redeploying.

## Product Purpose

Manager UI for the AI Gateway Orchestrator backend: register AI gateways (Anthropic subscription, generic API-key providers), order them by priority (1 = highest, N = lowest), pick the model, effort level and ultra mode per gateway. The backend routes prompts through gateways in that order, failing over with context summarization. Success: changing routing takes seconds and is obviously correct on screen.

## Positioning

Personal homelab control plane over the user's own provider subscriptions and keys — local-first (docker-compose; PostgreSQL on the home Proxmox cluster). Neighboring products are hosted LLM routers; this one is private, self-hosted, and single-tenant.

## Operating Context

Served by the .NET 11 API (port 8080 in docker-compose; Vite dev proxy in development). Desktop browser, dark-first developer-tool aesthetic. The user is the operator and the only admin.

## Capabilities and Constraints

- Gateway CRUD; priority reorder (integer ≥ 1); model listing per provider when supported; effort levels low/medium/high/max; ultra mode flag.
- Contract facts the UI must preserve: credentials are write-only (API never returns them; sending empty credentials wipes stored ones); providerType is create-only (PUT has no field).
- No routing-status/health endpoint exists yet — dashboard status is derived (placeholder "configured").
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

ASSUMPTION (unconfirmed — user AFK): WCAG AA contrast and full keyboard operability are the bar. Known gap to close in polish: the delete confirm dialog has no focus trap.
