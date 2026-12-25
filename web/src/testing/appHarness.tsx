import { render } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { vi } from "vitest";

import { createAppRoutes } from "../App";
import type {
  ApiKey,
  CredentialField,
  Credentials,
  GatewayConfiguration,
  GatewayHealth,
  ModelCatalog,
  ModelInfo,
  PromptResponse,
  RoutingHistoryEntry,
  UsageReport,
} from "../api/types";
import type { AuthState } from "../features/auth/AuthProvider";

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
  /**
   * Answers GET /api/usage. A plain object is the 200 body; a function
   * decides per call (it may return a pending promise). Default: no usage.
   */
  usage?: UsageReport | Record<string, unknown> | ((days: number) => Response | Promise<Response>);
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
  /**
   * Answers POST /api/models/{providerType}/preview. A list is the 200 body;
   * a function decides per call (it may return a pending promise). Default:
   * `models`, after the contract's checks (subscription needs nothing, other
   * types need every required schema credential, typed or stored).
   */
  previewModels?:
    | ModelInfo[]
    | ((request: PreviewCall) => Response | Promise<Response>);
  /** Error status of the preview, answered with a ProblemDetails carrying previewDetail. */
  previewStatus?: number;
  previewDetail?: string;
  /** Error status of PATCH .../enabled, answered with enabledProblem. */
  enabledStatus?: number;
  enabledProblem?: unknown;
  /** When true, PATCH .../enabled rejects with a network-level TypeError. */
  rejectEnabled?: boolean;
  /**
   * Answers GET /api/models/catalog. A plain object is the 200 body; a
   * function decides per call (it may return a pending promise). Default: a
   * catalog with no groups.
   */
  modelCatalog?: ModelCatalog | Record<string, unknown> | ((call: CatalogCall) => Response | Promise<Response>);
  /** Server-side session and key state. Default: setup done, signed in as admin. */
  auth?: AuthStubOptions;
  /** Health per gateway id on gateway responses. Ids without an entry are up. */
  gatewayHealth?: Record<string, GatewayHealth>;
  /** Error status of POST .../health/reset, answered with healthResetProblem. */
  healthResetStatus?: number;
  healthResetProblem?: unknown;
  /** 200 body of GET /api/sessions, or a per-call answer. Default: []. */
  sessions?: unknown[] | (() => Response | Promise<Response>);
  /**
   * Answers GET /api/sessions/{key}/events. A record maps session keys to
   * every event (oldest first; `after` filters by occurredAt); a function
   * decides per call. Default: [] for any key.
   */
  sessionEvents?:
    | Record<string, unknown[]>
    | ((call: EventsCall) => Response | Promise<Response>);
  /** Answers GET /api/events/recent: a list (sent as-is) or a per-call answer. Default: []. */
  recentEvents?: unknown[] | ((call: EventsCall) => Response | Promise<Response>);
}

/** GET /api/usage body for a period in which nothing was routed. */
export function emptyUsage(days: number): UsageReport {
  return { days, from: "2026-06-01", to: "2026-06-01", gateways: [] };
}

export interface EventsCall {
  /** Decoded session key; undefined for /api/events/recent. */
  sessionKey?: string;
  after: string | null;
  limit: number | null;
}

/** Health of a gateway nothing has gone wrong with. */
export const HEALTH_UP: GatewayHealth = {
  state: "up",
  downUntil: null,
  consecutiveFailures: 0,
  tripCount: 0,
  lastFailureAt: null,
  lastFailureReason: null,
  lastSuccessAt: null,
};

function eventsCall(url: string, sessionKey?: string): EventsCall {
  const params = new URL(url, "http://localhost").searchParams;
  const limit = params.get("limit");
  return { sessionKey, after: params.get("after"), limit: limit === null ? null : Number(limit) };
}

function eventsAfter(events: unknown[], after: string | null): unknown[] {
  if (after === null) return events;
  return events.filter((event) => String((event as { occurredAt?: unknown }).occurredAt) > after);
}

export interface AuthStubOptions {
  /** Default false. */
  setupRequired?: boolean;
  /** Whether the session cookie is valid. Default true unless setupRequired. */
  loggedIn?: boolean;
  /** Default TEST_ADMIN.username. */
  username?: string;
  /** Default TEST_ADMIN.password. */
  password?: string;
  /** Default TEST_SETUP_CODE. */
  setupCode?: string;
  legacyApiKeyConfigured?: boolean;
  /** Stored keys, newest first. */
  apiKeys?: ApiKey[];
  /** Overrides the 200 body of POST /api/setup and POST /api/api-keys "key". */
  newKeySecret?: string;
}

/** Test-only credentials of the stubbed admin. */
export const TEST_ADMIN = { username: "admin", password: "correct-horse-battery" } as const;
export const TEST_SETUP_CODE = "ABCD-EFGH-JKLM";
export const TEST_NEW_KEY = "aigw_TestSecretValue0123456789abcdefghijklmnop";

const ANONYMOUS_ENDPOINTS = new Set(["/api/setup/status", "/api/setup", "/api/auth/login"]);

function normalizeCode(code: string): string {
  return code.replace(/[\s-]/g, "").toUpperCase();
}

export interface CatalogCall {
  /** True when the request carried ?refresh=true. */
  refresh: boolean;
}

/** The default GET /api/models/catalog body: nothing known yet. */
export const EMPTY_MODEL_CATALOG = { groups: [], fetchedAt: "2026-06-01T12:00:00Z" };

export interface PreviewCall {
  providerType: string;
  credentials: Credentials;
  gatewayId: string | null;
}

/**
 * Fixture gateways may predate the enable flags (they default to on) and the
 * credential summary (no stored keys).
 */
export type GatewayFixture = Omit<
  GatewayConfiguration,
  "enabled" | "providerTypeEnabled" | "credentialKeys" | "baseUrl" | "fallbackModelIds" | "modelMappings"
> &
  Partial<Pick<GatewayConfiguration, "enabled" | "providerTypeEnabled" | "credentialKeys" | "baseUrl" | "fallbackModelIds" | "modelMappings">>;

function withEnableFlags(config: GatewayFixture): GatewayConfiguration {
  return {
    ...config,
    enabled: config.enabled ?? true,
    providerTypeEnabled: config.providerTypeEnabled ?? true,
    // A saved gateway holds its type's required credentials unless the test says otherwise.
    credentialKeys: config.credentialKeys ?? requiredKeys(config.providerType),
    baseUrl: config.baseUrl ?? null,
    fallbackModelIds: config.fallbackModelIds ?? [],
    modelMappings: config.modelMappings ?? [],
  };
}

/** The contract's credential schema per provider type. */
export const CREDENTIAL_SCHEMA: Record<string, CredentialField[]> = {
  "anthropic-subscription": [
    { key: "oauthAccessToken", required: true, secret: true, example: "sk-ant-oat01-...", description: "Token printed by `claude setup-token`." },
  ],
  "anthropic-api-key": [
    { key: "apiKey", required: true, secret: true, example: "sk-ant-api03-...", description: "Anthropic API key, or the key of an Anthropic-compatible service." },
    { key: "baseUrl", required: false, secret: false, example: "https://api.anthropic.com", description: "Only for an Anthropic-compatible service; leave empty for Anthropic." },
  ],
  "api-key": [
    { key: "baseUrl", required: true, secret: false, example: "https://api.openai.com", description: "Base URL of the OpenAI-compatible service, without /v1." },
    { key: "apiKey", required: true, secret: true, example: "sk-...", description: "API key of that service." },
  ],
};

function requiredKeys(providerType: string): string[] {
  return (CREDENTIAL_SCHEMA[providerType] ?? []).filter((field) => field.required).map((field) => field.key);
}

const KNOWN_PROVIDER_TYPES = ["anthropic-subscription", "anthropic-api-key", "api-key"] as const;

/** Stored keys in schema order, then alphabetical (the contract's order). */
function orderedKeys(providerType: string, keys: Iterable<string>): string[] {
  const schemaOrder = (CREDENTIAL_SCHEMA[providerType] ?? []).map((field) => field.key);
  const rank = (key: string) => {
    const index = schemaOrder.indexOf(key);
    return index === -1 ? schemaOrder.length : index;
  };
  return [...new Set(keys)].sort((a, b) => rank(a) - rank(b) || a.localeCompare(b));
}

/** Applies a create/update credential change to the stored summary. */
function applyCredentials(
  current: Pick<GatewayConfiguration, "providerType" | "credentialKeys" | "baseUrl">,
  credentials: Credentials | undefined,
  removeKeys: readonly string[] | undefined,
): Pick<GatewayConfiguration, "credentialKeys" | "baseUrl"> {
  const keys = new Set(current.credentialKeys.filter((key) => !(removeKeys ?? []).includes(key)));
  let baseUrl = (removeKeys ?? []).includes("baseUrl") ? null : current.baseUrl;
  for (const [key, value] of Object.entries(credentials ?? {})) {
    if (value.trim() === "") continue;
    keys.add(key);
    if (key === "baseUrl") baseUrl = value;
  }
  return { credentialKeys: orderedKeys(current.providerType, keys), baseUrl };
}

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
  const health = new Map<string, GatewayHealth>(Object.entries(options.gatewayHealth ?? {}));
  let nextId = 1;

  function withHealth(config: GatewayConfiguration): GatewayConfiguration {
    return { ...config, health: health.get(config.id) ?? HEALTH_UP };
  }

  let hangNext = false;

  const auth = {
    setupRequired: options.auth?.setupRequired ?? false,
    loggedIn: options.auth?.loggedIn ?? !(options.auth?.setupRequired ?? false),
    username: options.auth?.username ?? TEST_ADMIN.username,
    password: options.auth?.password ?? TEST_ADMIN.password,
    setupCode: options.auth?.setupCode ?? TEST_SETUP_CODE,
    legacyApiKeyConfigured: options.auth?.legacyApiKeyConfigured ?? false,
    newKeySecret: options.auth?.newKeySecret ?? TEST_NEW_KEY,
  };
  const apiKeys: ApiKey[] = [...(options.auth?.apiKeys ?? [])];
  let nextKeyId = 1;

  function newKey(name: string) {
    const created = {
      id: `key-${nextKeyId++}`,
      name,
      prefix: auth.newKeySecret.slice(5, 13),
      createdAt: NOW,
      lastUsedAt: null,
      revokedAt: null,
    };
    apiKeys.unshift(created);
    return { ...created, key: auth.newKeySecret };
  }

  function problem(status: number, detail: string, errors?: Record<string, string[]>) {
    return jsonResponse(status, { status, title: "Error", detail, ...(errors ? { errors } : {}) });
  }

  function answerAuth(url: string, method: string, body: unknown): Response | undefined {
    const input = (body ?? {}) as Record<string, string | undefined>;
    if (url === "/api/setup/status" && method === "GET") {
      return jsonResponse(200, { setupRequired: auth.setupRequired, legacyApiKeyConfigured: auth.legacyApiKeyConfigured });
    }
    if (url === "/api/setup" && method === "POST") {
      if (!auth.setupRequired) return problem(409, "Setup is already complete.");
      if ((input.password ?? "").length < 12) return problem(400, "Password must be at least 12 characters.");
      if (normalizeCode(input.setupCode ?? "") !== normalizeCode(auth.setupCode)) {
        return problem(400, "The setup code is not valid.");
      }
      auth.setupRequired = false;
      auth.loggedIn = true;
      auth.username = input.username ?? "";
      auth.password = input.password ?? "";
      return jsonResponse(200, { username: auth.username, apiKey: newKey("Claude Code") });
    }
    if (url === "/api/auth/login" && method === "POST") {
      if (auth.setupRequired) return problem(409, "Complete setup first.");
      if (input.username !== auth.username || input.password !== auth.password) {
        return problem(401, "Wrong username or password.");
      }
      auth.loggedIn = true;
      return jsonResponse(200, { username: auth.username });
    }
    if (!ANONYMOUS_ENDPOINTS.has(url) && url.startsWith("/api/") && !auth.loggedIn) {
      return jsonResponse(401, { status: 401, title: "Unauthorized" });
    }
    if (url === "/api/auth/logout" && method === "POST") {
      auth.loggedIn = false;
      return new Response(null, { status: 204 });
    }
    if (url === "/api/auth/me" && method === "GET") return jsonResponse(200, { username: auth.username });
    if (url === "/api/auth/password" && method === "PUT") {
      if (input.currentPassword !== auth.password) return problem(400, "The current password is wrong.");
      if ((input.newPassword ?? "").length < 12) return problem(400, "Password must be at least 12 characters.");
      auth.password = input.newPassword ?? "";
      return new Response(null, { status: 204 });
    }
    if (url === "/api/api-keys" && method === "GET") return jsonResponse(200, apiKeys);
    if (url === "/api/api-keys" && method === "POST") {
      const name = (input.name ?? "").trim();
      if (name === "" || name.length > 100) {
        return problem(400, "One or more validation errors occurred.", { Name: ["Name must be 1-100 characters."] });
      }
      return jsonResponse(201, newKey(name));
    }
    const keyMatch = url.match(/^\/api\/api-keys\/([^/]+)$/);
    if (keyMatch && method === "DELETE") {
      const index = apiKeys.findIndex((key) => key.id === decodeURIComponent(keyMatch[1]));
      if (index === -1) return problem(404, "API key not found.");
      apiKeys[index] = { ...apiKeys[index], revokedAt: apiKeys[index].revokedAt ?? NOW };
      return new Response(null, { status: 204 });
    }
    return undefined;
  }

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

    const authAnswer = answerAuth(url, method, body);
    if (authAnswer !== undefined) return authAnswer;

    if (url === "/api/gateway-configurations") {
      if (method === "GET") return jsonResponse(200, [...store.values()].map(withHealth));
      if (method === "POST") {
        if (options.rejectPost) throw new TypeError("Failed to fetch");
        if (options.postStatus !== undefined && options.postStatus >= 400) {
          return jsonResponse(options.postStatus, options.postProblem ?? {});
        }
        const { credentials, ...created } = body as Omit<GatewayFixture, "id" | "createdAt" | "updatedAt"> & {
          credentials?: Credentials;
        };
        const config = withEnableFlags({
          id: `gw-${nextId++}`,
          createdAt: NOW,
          updatedAt: NOW,
          ...created,
          providerTypeEnabled: !typesOff.has(created.providerType),
          ...applyCredentials({ providerType: created.providerType, credentialKeys: [], baseUrl: null }, credentials, undefined),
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
          KNOWN_PROVIDER_TYPES.map((providerType) => ({
            providerType,
            enabled: true,
            credentials: CREDENTIAL_SCHEMA[providerType],
          })),
      );
    }

    const healthResetMatch = url.match(/^\/api\/gateway-configurations\/([^/]+)\/health\/reset$/);
    if (healthResetMatch && method === "POST") {
      const id = decodeURIComponent(healthResetMatch[1]);
      if (options.healthResetStatus !== undefined) {
        return jsonResponse(options.healthResetStatus, options.healthResetProblem ?? {});
      }
      if (!store.has(id)) {
        return jsonResponse(404, { status: 404, title: "Not Found", detail: `Gateway ${id} not found` });
      }
      health.delete(id);
      return new Response(null, { status: 204 });
    }

    if ((url === "/api/sessions" || url.startsWith("/api/sessions?")) && method === "GET") {
      const answer = options.sessions;
      if (typeof answer === "function") return answer();
      return jsonResponse(200, answer ?? []);
    }

    const sessionEventsMatch = url.match(/^\/api\/sessions\/([^/?]+)\/events(\?.*)?$/);
    if (sessionEventsMatch && method === "GET") {
      const call = eventsCall(url, decodeURIComponent(sessionEventsMatch[1]));
      const answer = options.sessionEvents;
      if (typeof answer === "function") return answer(call);
      return jsonResponse(200, eventsAfter(answer?.[call.sessionKey ?? ""] ?? [], call.after));
    }

    if ((url === "/api/events/recent" || url.startsWith("/api/events/recent?")) && method === "GET") {
      const answer = options.recentEvents;
      if (typeof answer === "function") return answer(eventsCall(url));
      return jsonResponse(200, answer ?? []);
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
          ? jsonResponse(200, withHealth(store.get(id)!))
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
        const { credentials, removeCredentialKeys, ...changes } = body as Partial<GatewayConfiguration> & {
          credentials?: Credentials;
          removeCredentialKeys?: string[];
        };
        const current = store.get(id)!;
        const merged = {
          ...current,
          ...changes,
          ...applyCredentials(current, credentials, removeCredentialKeys),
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

    if (url.startsWith("/api/usage?") && method === "GET") {
      const days = Number(new URL(url, "http://localhost").searchParams.get("days"));
      const answer = options.usage;
      if (typeof answer === "function") return answer(days);
      return jsonResponse(200, answer ?? emptyUsage(days));
    }

    if ((url === "/api/models/catalog" || url.startsWith("/api/models/catalog?")) && method === "GET") {
      const answer = options.modelCatalog;
      if (typeof answer === "function") return answer({ refresh: url.endsWith("?refresh=true") });
      return jsonResponse(200, answer ?? EMPTY_MODEL_CATALOG);
    }

    const previewMatch = url.match(/^\/api\/models\/([^/]+)\/preview$/);
    if (previewMatch && method === "POST") {
      const request = body as { credentials?: Credentials; gatewayId?: string | null } | undefined;
      const call: PreviewCall = {
        providerType: decodeURIComponent(previewMatch[1]),
        credentials: request?.credentials ?? {},
        gatewayId: request?.gatewayId ?? null,
      };
      return answerPreview(call);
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

  function answerPreview(call: PreviewCall): Response | Promise<Response> {
    const answer = options.previewModels;
    if (typeof answer === "function") return answer(call);
    if (options.previewStatus !== undefined) {
      return jsonResponse(options.previewStatus, {
        status: options.previewStatus,
        title: "Bad Gateway",
        detail: options.previewDetail ?? "HTTP 401: credentials rejected",
      });
    }
    const stored = call.gatewayId === null ? undefined : store.get(call.gatewayId);
    if (call.gatewayId !== null && stored === undefined) {
      return jsonResponse(404, { status: 404, title: "Not Found", detail: `Gateway ${call.gatewayId} not found` });
    }
    const list = answer ?? options.models ?? [];
    if (call.providerType === "anthropic-subscription") return jsonResponse(200, list);
    const missing = (CREDENTIAL_SCHEMA[call.providerType] ?? [])
      .filter((field) => field.required)
      .map((field) => field.key)
      .filter((key) => !(call.credentials[key]?.trim()) && !(stored?.credentialKeys ?? []).includes(key));
    if (missing.length > 0) {
      return jsonResponse(400, {
        status: 400,
        title: "Bad Request",
        detail: `Fill in ${missing.join(" and ")} to list models.`,
      });
    }
    return jsonResponse(200, list);
  }

  vi.stubGlobal("fetch", fetchStub);

  return {
    fetchStub,
    /** Makes the NEXT request hang forever (simulates a slow network). */
    hangNextRequest() {
      hangNext = true;
    },
    log,
    store,
    /** Health per gateway id; absent ids are up. */
    health,
    apiKeys,
    /** Server-side auth state; tests may flip it (e.g. expire the session). */
    auth,
    /** Makes every later session request answer 401, as when the cookie expires. */
    expireSession() {
      auth.loggedIn = false;
    },
    requests(method: string, urlPrefix?: string): FetchLogEntry[] {
      return log.filter(
        (entry) =>
          entry.method === method &&
          (urlPrefix === undefined || entry.url.startsWith(urlPrefix)),
      );
    },
  };
}

export interface RenderAppOptions {
  /**
   * Session at start. Default: signed in as TEST_ADMIN with no request.
   * "server" asks GET /api/setup/status and GET /api/auth/me like the real
   * app (pair it with installFetchStub's `auth`); an AuthState seeds it.
   */
  auth?: "server" | AuthState;
}

const SIGNED_IN_ADMIN: AuthState = { status: "authenticated", username: TEST_ADMIN.username };

/**
 * Renders the real route tree in a memory data router (useBlocker needs one).
 * The returned `router` exposes the current location for assertions.
 */
export function renderApp(initialPath: string, { auth = SIGNED_IN_ADMIN }: RenderAppOptions = {}) {
  const routes = createAppRoutes({ initialAuthState: auth === "server" ? undefined : auth });
  const router = createMemoryRouter(routes, { initialEntries: [initialPath] });
  return { ...render(<RouterProvider router={router} />), router };
}
