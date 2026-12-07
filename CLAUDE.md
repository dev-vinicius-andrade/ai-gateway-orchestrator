# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

AI Gateway Orchestrator: a centralized home gateway that routes prompts to multiple AI providers with priority-based failover. Manages subscriptions and API keys, allows model/effort configuration, and summarizes context when failing over between gateways.

## Architecture

**Backend**: .NET (see `/develop:dotnet` skill for development patterns)
- Gateway orchestration layer with priority-based routing (1 = highest priority, N = lowest)
- Provider adapters for subscription-based (Anthropic) and API key-based gateways
- Context summarization service for failover scenarios
- PostgreSQL database (hosted Proxmox cluster)

**Frontend**: React (see `/develop:react` skill for development patterns)
- Manager UI for gateway priority configuration
- Model selection interface (fetches available models from providers when supported)
- Effort level and ultra mode toggles
- Design system: see `/design-philosophy` skill

**Key workflows**:
- `/impeccable` for design improvements and polish
- Parallel work uses `/orchestrate:team` skill

## Core Features

1. **Priority-based routing**: Define gateway order (1 → N); if gateway fails, delegate to next
2. **Failover context**: When a gateway fails, collect and summarize recent messages/context before delegating
3. **Model configuration**: Per-gateway model selection using provider's available models list
4. **Effort controls**: Model, effort level, and ultra mode settings per configuration
5. **Provider types**: Both subscription-based and API key-based gateways supported

## Development Commands

Backend (solution `AiGatewayOrchestrator.slnx`, .NET 11):
- Build: `dotnet build AiGatewayOrchestrator.slnx`
- Test everything: `dotnet test AiGatewayOrchestrator.slnx`
- One test project: `dotnet test tests/AiGatewayOrchestrator.Domain.Tests`
- Run API locally: `dotnet run --project src/AiGatewayOrchestrator.Api`
- Full stack with PostgreSQL: `docker compose up --build`
- New EF migration: `dotnet ef migrations add <Name> --project src/AiGatewayOrchestrator.Infrastructure`

Frontend (app in `web/`, Vite + React 19 + TypeScript strict):
- Install: `cd web && npm install`
- Dev server (proxies `/api` to localhost:8080): `cd web && npm run dev`
- Build: `cd web && npm run build`
- Test: `cd web && npm test` (vitest + @testing-library/react)
- One test file: `cd web && npx vitest run src/pages/DashboardPage.test.tsx`

## Project Structure

```
/
├── AiGatewayOrchestrator.slnx
├── Directory.Build.props            # net11.0, Nullable, LangVersion 15
├── src/
│   ├── AiGatewayOrchestrator.Domain            # aggregate, value objects, provider interfaces, exceptions
│   ├── AiGatewayOrchestrator.Application       # RoutingEngine, ContextSummarizer, app services, DTOs
│   ├── AiGatewayOrchestrator.Infrastructure    # EF Core/Npgsql repository, provider adapters, migrations
│   └── AiGatewayOrchestrator.Api               # controllers, DomainExceptionHandler, Program.cs, Dockerfile
├── tests/                           # xUnit + NSubstitute, one project per src project
└── docker-compose.yml               # postgres:16-alpine + API
```