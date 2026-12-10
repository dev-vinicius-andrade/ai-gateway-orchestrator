import { render } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { vi } from "vitest";

import { appRoutes } from "../App";
import type {
  GatewayConfiguration,
  ModelInfo,
  PromptResponse,
  RoutingHistoryEntry,
} from "../api/types";

export interface FetchLogEntry {
  method: string;
  url: string;
  body?: unknown;
}

export interface StubOptions {
  /** Fixtures without enabled / providerTypeEnabled default to true. */
  initialConfigs?: GatewayFixture[];
  models?: ModelInfo[];
  /** Status returned by GET /api/models/{providerType}. */
  modelsStatus?: number;
  /**
   * 200 body of GET /api/gateway-configurations/{id}/models. When omitted
   * the endpoint answers 404 like an unknown route.
   */
  gatewayModels?: ModelInfo[];
  /** Error status of GET /api/gateway-configurations/{id}/models (ProblemDetails). */
  gatewayModelsStatus?: number;
  /**
   * Raw 200 body of GET /api/gateway-configurations/{id}/status, keyed by
   * gateway id. Ids without an entry answer 404 (probe fails -> Unknown).
   */
  routingStatuses?: Record<string, unknown>;
  /** Status returned by POST /api/gateway-configurations. */
  postStatus?: number;
  postProblem?: unknown;
  /** Status returned by PUT /api/gateway-configurations/{id}. */
  putStatus?: number;
  putProblem?: unknown;
  /** When true, POST rejects with a network-level TypeError (fetch failed). */
  rejectPost?: boolean;
  /** Entries returned by GET /api/routing-history. */
  routingHistory?: RoutingHistoryEntry[];
  /** 200 body of POST /api/prompts. */
  promptResponse?: PromptResponse;
  /** Error status of POST /api/prompts, answered with promptProblem. */
  promptStatus?: number;
  promptProblem?: unknown;
  /** When true, POST /api/prompts rejects with a network-level TypeError. */
  rejectPrompt?: boolean;
  /**
   * Answers POST /api/gateway-configurations/{id}/compatibility. A plain
   * object is sent as the 200 body; a function decides per call (it may
   * return a pending promise to hold the request open). Ids without an
   * answer get 404 ProblemDetails.
   */
  compatibility?:
    | Record<string, unknown>
    | ((id: string) => Response | Promise<Response>);
  /** Error status of POST .../claude-code-copy, answered with claudeCodeCopyProblem. */
  claudeCodeCopyStatus?: number;
  claudeCodeCopyProblem?: unknown;
  /** When true, POST .../claude-code-copy rejects with a network-level TypeError. */
  rejectClaudeCodeCopy?: boolean;
  /**
   * 200 body of GET /api/provider-types. Defaults to every known type
   * enabled; types listed with enabled false also mark created gateways.
   */
  providerTypes?: unknown;
  /** Error status of GET /api/provider-types (ProblemDetails). */
  providerTypesStatus?: number;
  /** Error status of PATCH .../enabled, answered with enabledProblem. */
  enabledStatus?: number;
  enabledProblem?: unknown;
  /** When true, PATCH .../enabled rejects with a network-level TypeError. */
  rejectEnabled?: boolean;
}

/** Fixture gateways may predate the enable flags: they default to on. */
type GatewayFixture = Omit<GatewayConfiguration, "enabled" | "providerTypeEnabled"> &
  Partial<Pick<GatewayConfiguration, "enabled" | "providerTypeEnabled">>;

function withEnableFlags(config: GatewayFixture): GatewayConfiguration {
  return { ...config, enabled: config.enabled ?? true, providerTypeEnabled: config.providerTypeEnabled ?? true };
}

const KNOWN_PROVIDER_TYPES = ["anthropic-subscription", "anthropic-api-key", "api-key"] as const;

function disabledProviderTypes(providerTypes: unknown): Set<string> {
  if (!Array.isArray(providerTypes)) return new Set();
  return new Set(
    providerTypes
      .filter((item: { enabled?: unknown }) => item?.enabled === false)
      .map((item: { providerType?: unknown }) => String(item.providerType)),
  );
}

const DEFAULT_PROMPT_RESPONSE: PromptResponse = {
  content: "pong",
  modelUsed: "claude-fable-5-2",
  tokensUsed: 12,
};

export function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

const NOW = "2026-06-01T12:00:00Z";

/**
 * In-memory implementation of the frozen backend contract, wired to
 * global.fetch so <App /> exercises every page for real.
 */
export function installFetchStub(options: StubOptions = {}) {
  const log: FetchLogEntry[] = [];
  const store = new Map<string, GatewayConfiguration>(
    (options.initialConfigs ?? []).map((config) => [config.id, withEnableFlags(config)]),
  );
  const typesOff = disabledProviderTypes(options.providerTypes);
  let nextId = 1;

  let hangNext = false;

  const fetchStub = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? "GET";
    let body: unknown;
    if (typeof init?.body === "string") {
      try {
        body = JSON.parse(init.body);
      } catch {
        body = init.body;
      }
    }
    log.push({ method, url, body });
    if (hangNext) {
      hangNext = false;
      return new Promise<Response>(() => {});
    }

    if (url === "/api/gateway-configurations") {
      if (method === "GET") return jsonResponse(200, [...store.values()]);
      if (method === "POST") {
        if (options.rejectPost) throw new TypeError("Failed to fetch");
        if (options.postStatus !== undefined && options.postStatus >= 400) {
          return jsonResponse(options.postStatus, options.postProblem ?? {});
        }
        const created = body as Omit<GatewayFixture, "id" | "createdAt" | "updatedAt">;
        const config = withEnableFlags({
          id: `gw-${nextId++}`,
          createdAt: NOW,
          updatedAt: NOW,
          ...created,
          providerTypeEnabled: !typesOff.has(created.providerType),
        });
        store.set(config.id, config);
        return jsonResponse(201, config);
      }
    }

    if (url === "/api/provider-types" && method === "GET") {
      if (options.providerTypesStatus !== undefined) {
        return jsonResponse(options.providerTypesStatus, {
          status: options.providerTypesStatus,
          title: "Server error",
        });
      }
      return jsonResponse(
        200,
        options.providerTypes ??
          KNOWN_PROVIDER_TYPES.map((providerType) => ({ providerType, enabled: true })),
      );
    }

    const enabledMatch = url.match(/^\/api\/gateway-configurations\/([^/]+)\/enabled$/);
    if (enabledMatch && method === "PATCH") {
      const id = decodeURIComponent(enabledMatch[1]);
      if (options.rejectEnabled) throw new TypeError("Failed to fetch");
      if (options.enabledStatus !== undefined) {
        return jsonResponse(options.enabledStatus, options.enabledProblem ?? {});
      }
      const current = store.get(id);
      if (current === undefined) {
        return jsonResponse(404, { status: 404, title: "Not Found", detail: `Gateway ${id} not found` });
      }
      const enabled = (body as { enabled?: unknown } | undefined)?.enabled;
      if (typeof enabled !== "boolean") {
        return jsonResponse(400, { status: 400, title: "Bad Request", detail: "enabled is required" });
      }
      const updated = { ...current, enabled, updatedAt: NOW };
      store.set(id, updated);
      return jsonResponse(200, updated);
    }

    const gatewayModelsMatch = url.match(/^\/api\/gateway-configurations\/([^/]+)\/models$/);
    if (gatewayModelsMatch && method === "GET") {
      const id = decodeURIComponent(gatewayModelsMatch[1]);
      if (options.gatewayModelsStatus !== undefined) {
        return jsonResponse(options.gatewayModelsStatus, {
          status: options.gatewayModelsStatus,
          title: options.gatewayModelsStatus === 404 ? "Not Found" : "Bad Gateway",
          detail: `Listing models for gateway ${id} failed`,
        });
      }
      if (options.gatewayModels !== undefined && store.has(id)) {
        return jsonResponse(200, options.gatewayModels);
      }
      return jsonResponse(404, { status: 404, title: "Not Found" });
    }

    const statusMatch = url.match(/^\/api\/gateway-configurations\/([^/]+)\/status$/);
    if (statusMatch && method === "GET") {
      const id = decodeURIComponent(statusMatch[1]);
      const statusBody = options.routingStatuses?.[id];
      return statusBody === undefined
        ? jsonResponse(404, { status: 404, title: "Not Found" })
        : jsonResponse(200, statusBody);
    }

    const compatibilityMatch = url.match(
      /^\/api\/gateway-configurations\/([^/]+)\/compatibility$/,
    );
    if (compatibilityMatch && method === "POST") {
      const id = decodeURIComponent(compatibilityMatch[1]);
      const answer = options.compatibility;
      if (typeof answer === "function") return answer(id);
      const result = answer?.[id];
      return result === undefined
        ? jsonResponse(404, { status: 404, title: "Not Found", detail: `Gateway ${id} not found` })
        : jsonResponse(200, result);
    }

    const copyMatch = url.match(/^\/api\/gateway-configurations\/([^/]+)\/claude-code-copy$/);
    if (copyMatch && method === "POST") {
      const id = decodeURIComponent(copyMatch[1]);
      if (options.rejectClaudeCodeCopy) throw new TypeError("Failed to fetch");
      if (options.claudeCodeCopyStatus !== undefined) {
        return jsonResponse(options.claudeCodeCopyStatus, options.claudeCodeCopyProblem ?? {});
      }
      const source = store.get(id);
      if (source === undefined) {
        return jsonResponse(404, { status: 404, title: "Not Found", detail: `Gateway ${id} not found` });
      }
      const lastPriority = Math.max(0, ...[...store.values()].map((config) => config.priority));
      const copy: GatewayConfiguration = {
        ...source,
        id: `gw-${nextId++}`,
        name: `${source.name} (Claude Code)`,
        providerType: "anthropic-api-key",
        priority: lastPriority + 1,
        createdAt: NOW,
        updatedAt: NOW,
      };
      store.set(copy.id, copy);
      return jsonResponse(201, copy);
    }

    const configMatch = url.match(/^\/api\/gateway-configurations\/([^/]+)$/);
    if (configMatch) {
      const id = decodeURIComponent(configMatch[1]);
      if (method === "GET") {
        return store.has(id)
          ? jsonResponse(200, store.get(id))
          : jsonResponse(404, {
              status: 404,
              title: "Not Found",
              detail: `Gateway ${id} not found`,
            });
      }
      if (method === "PUT") {
        if (options.putStatus !== undefined && options.putStatus >= 400) {
          return jsonResponse(options.putStatus, options.putProblem ?? {});
        }
        if (!store.has(id)) {
          return jsonResponse(404, {
            status: 404,
            title: "Not Found",
            detail: `Gateway ${id} not found`,
          });
        }
        const merged = {
          ...store.get(id)!,
          ...(body as Partial<GatewayConfiguration>),
          updatedAt: NOW,
        };
        store.set(id, merged);
        return jsonResponse(200, merged);
      }
      if (method === "DELETE") {
        store.delete(id);
        return new Response(null, { status: 204 });
      }
    }

    if (url === "/api/prompts" && method === "POST") {
      if (options.rejectPrompt) throw new TypeError("Failed to fetch");
      if (options.promptStatus !== undefined) {
        return jsonResponse(options.promptStatus, options.promptProblem ?? {});
      }
      return jsonResponse(200, options.promptResponse ?? DEFAULT_PROMPT_RESPONSE);
    }

    if (url.startsWith("/api/routing-history") && method === "GET") {
      return jsonResponse(200, options.routingHistory ?? []);
    }

    if (url.startsWith("/api/models/")) {
      if (options.modelsStatus !== undefined) {
        return jsonResponse(options.modelsStatus, {
          status: options.modelsStatus,
          title: "Provider error",
          detail: "The provider models endpoint failed",
        });
      }
      return jsonResponse(200, options.models ?? []);
    }

    return jsonResponse(404, { title: "Not Found" });
  });

  vi.stubGlobal("fetch", fetchStub);

  return {
    fetchStub,
    /** Makes the NEXT request hang forever (simulates a slow network). */
    hangNextRequest() {
      hangNext = true;
    },
    log,
    store,
    requests(method: string, urlPrefix?: string): FetchLogEntry[] {
      return log.filter(
        (entry) =>
          entry.method === method &&
          (urlPrefix === undefined || entry.url.startsWith(urlPrefix)),
      );
    },
  };
}

/**
 * Renders the real route tree in a memory data router (useBlocker needs one).
 * The returned `router` exposes the current location for assertions.
 */
export function renderApp(initialPath: string) {
  const router = createMemoryRouter(appRoutes, { initialEntries: [initialPath] });
  return { ...render(<RouterProvider router={router} />), router };
}
