import type {
  CreateGatewayConfigurationRequest,
  CredentialField,
  Credentials,
  ModelPreviewRequest,
  GatewayCompatibilityResult,
  GatewayConfiguration,
  GatewayRoutingStatus,
  ModelCatalog,
  ModelCatalogGroup,
  ModelCatalogRequest,
  ModelInfo,
  ProblemDetails,
  PromptRequest,
  PromptResponse,
  ProviderTypeInfo,
  RoutingHistoryEntry,
  UpdateGatewayConfigurationRequest,
} from "./types";

function firstMessage(problem: ProblemDetails, status: number): string {
  const firstValidationError = Object.values(problem.errors ?? {}).flat()[0];
  return (
    firstValidationError ??
    problem.detail ??
    problem.title ??
    `Request failed with status ${status}`
  );
}

export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;

  constructor(status: number, problem: ProblemDetails) {
    super(firstMessage(problem, status));
    this.name = "ApiError";
    this.status = status;
    this.problem = problem;
  }
}

const BASE = "/api";

/**
 * Minimal boundary check so a malformed payload becomes a recoverable
 * ApiError instead of crashing pages downstream (e.g. sorting).
 */
function isGatewayLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.id === "string" &&
    typeof candidate.name === "string" &&
    typeof candidate.priority === "number"
  );
}

function isBooleanOrMissing(value: unknown): boolean {
  return value === undefined || typeof value === "boolean";
}

function isStringArray(value: unknown): boolean {
  return Array.isArray(value) && value.every((item) => typeof item === "string");
}

/**
 * Gateway with the enable flags and credential summary checked; older
 * backends omit them.
 */
function isGatewayWithFlagsLike(value: unknown): boolean {
  if (!isGatewayLike(value)) return false;
  const candidate = value as Record<string, unknown>;
  return (
    isBooleanOrMissing(candidate.enabled) &&
    isBooleanOrMissing(candidate.providerTypeEnabled) &&
    (candidate.credentialKeys === undefined || isStringArray(candidate.credentialKeys)) &&
    (candidate.baseUrl === undefined || isStringOrNull(candidate.baseUrl))
  );
}

type GatewayPayload = Omit<
  GatewayConfiguration,
  "enabled" | "providerTypeEnabled" | "credentialKeys" | "baseUrl"
> & {
  enabled?: boolean;
  providerTypeEnabled?: boolean;
  credentialKeys?: string[];
  baseUrl?: string | null;
};

/**
 * Older backends omit the enable flags (everything they knew was active) and
 * the credential summary (nothing known about stored keys).
 */
function normalizeGateway(value: unknown): GatewayConfiguration {
  const payload = value as GatewayPayload;
  return {
    ...payload,
    enabled: payload.enabled ?? true,
    providerTypeEnabled: payload.providerTypeEnabled ?? true,
    credentialKeys: payload.credentialKeys ?? [],
    baseUrl: payload.baseUrl ?? null,
  };
}

function isCredentialFieldLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.key === "string" &&
    typeof candidate.required === "boolean" &&
    typeof candidate.secret === "boolean" &&
    typeof candidate.example === "string" &&
    typeof candidate.description === "string"
  );
}

function isProviderTypeInfoLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.providerType === "string" &&
    typeof candidate.enabled === "boolean" &&
    // Older backends omit the credential schema.
    (candidate.credentials === undefined ||
      candidate.credentials === null ||
      (Array.isArray(candidate.credentials) && candidate.credentials.every(isCredentialFieldLike)))
  );
}

function normalizeProviderType(value: unknown): ProviderTypeInfo {
  const payload = value as Omit<ProviderTypeInfo, "credentials"> & {
    credentials?: CredentialField[] | null;
  };
  return { ...payload, credentials: payload.credentials ?? null };
}

function isModelInfoLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.id === "string" &&
    typeof candidate.name === "string" &&
    typeof candidate.supportsUltraMode === "boolean"
  );
}

function isStringOrNull(value: unknown): boolean {
  return value === null || typeof value === "string";
}

function isStringNullOrMissing(value: unknown): boolean {
  return value === undefined || isStringOrNull(value);
}

function isModelCatalogGroupLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.source === "string" &&
    isStringNullOrMissing(candidate.gatewayId) &&
    isStringNullOrMissing(candidate.gatewayName) &&
    typeof candidate.providerType === "string" &&
    Array.isArray(candidate.models) &&
    candidate.models.every(isModelInfoLike) &&
    isStringNullOrMissing(candidate.error)
  );
}

function isModelCatalogLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    Array.isArray(candidate.groups) &&
    candidate.groups.every(isModelCatalogGroupLike) &&
    typeof candidate.fetchedAt === "string"
  );
}

/** Missing nullable fields become null. */
function normalizeCatalogGroup(value: unknown): ModelCatalogGroup {
  const payload = value as Partial<ModelCatalogGroup> & Pick<ModelCatalogGroup, "source" | "providerType" | "models">;
  return {
    source: payload.source,
    gatewayId: payload.gatewayId ?? null,
    gatewayName: payload.gatewayName ?? null,
    providerType: payload.providerType,
    models: payload.models,
    error: payload.error ?? null,
  };
}

function isRoutingAttemptLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.order === "number" &&
    typeof candidate.gatewayName === "string" &&
    typeof candidate.providerType === "string" &&
    typeof candidate.succeeded === "boolean" &&
    isStringOrNull(candidate.failureMessage)
  );
}

function isRoutingHistoryEntryLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.id === "string" &&
    typeof candidate.occurredAt === "string" &&
    (candidate.outcome === "succeeded" || candidate.outcome === "failed") &&
    isStringOrNull(candidate.servedByGatewayName) &&
    isStringOrNull(candidate.modelUsed) &&
    typeof candidate.durationMs === "number" &&
    Array.isArray(candidate.attempts) &&
    candidate.attempts.every(isRoutingAttemptLike)
  );
}

function isRoutingStatusLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    (candidate.status === "reachable" ||
      candidate.status === "unreachable" ||
      candidate.status === "unknown" ||
      candidate.status === "disabled") &&
    // Older backends omit `detail`; treat a missing field as null.
    (candidate.detail === undefined || isStringOrNull(candidate.detail))
  );
}

function isPromptResponseLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.content === "string" &&
    typeof candidate.modelUsed === "string" &&
    typeof candidate.tokensUsed === "number" &&
    // Routing details are newer fields; older backends omit them.
    (candidate.servedByGatewayName === undefined || typeof candidate.servedByGatewayName === "string") &&
    (candidate.attempts === undefined || typeof candidate.attempts === "number") &&
    (candidate.historyEntryId === undefined || isStringOrNull(candidate.historyEntryId))
  );
}

function isCompatibilityCheckLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.id === "string" &&
    typeof candidate.label === "string" &&
    (candidate.outcome === "passed" ||
      candidate.outcome === "failed" ||
      candidate.outcome === "skipped") &&
    (candidate.httpStatus === null || typeof candidate.httpStatus === "number") &&
    typeof candidate.durationMs === "number" &&
    isStringOrNull(candidate.detail)
  );
}

function isClaudeCodeVerdictLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    (candidate.verdict === "ready" ||
      candidate.verdict === "convertible" ||
      candidate.verdict === "unsupported" ||
      candidate.verdict === "claude-code-only") &&
    typeof candidate.message === "string"
  );
}

function isCompatibilityResultLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.gatewayId === "string" &&
    typeof candidate.gatewayName === "string" &&
    typeof candidate.providerType === "string" &&
    isStringOrNull(candidate.baseUrl) &&
    typeof candidate.modelId === "string" &&
    typeof candidate.checkedAt === "string" &&
    Array.isArray(candidate.checks) &&
    candidate.checks.every(isCompatibilityCheckLike) &&
    isClaudeCodeVerdictLike(candidate.claudeCode)
  );
}

async function parseProblem(response: Response): Promise<ProblemDetails> {
  try {
    const body: unknown = await response.json();
    if (body && typeof body === "object") return body as ProblemDetails;
  } catch {
    // body was empty or not JSON
  }
  return {};
}

async function requestRaw(
  url: string,
  init?: RequestInit,
): Promise<{ status: number; body: unknown }> {
  const headers = new Headers(init?.headers);
  if (init?.body !== undefined) headers.set("Content-Type", "application/json");

  const response = await fetch(url, { ...init, headers });

  if (!response.ok) {
    throw new ApiError(response.status, await parseProblem(response));
  }

  if (response.status === 204) return { status: response.status, body: undefined };

  return { status: response.status, body: await response.json() };
}

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const { body } = await requestRaw(url, init);
  return body as T;
}

function malformedResponse(status: number, endpoint: string, expectation: string): ApiError {
  return new ApiError(status, {
    status,
    title: "Malformed response",
    detail: `${endpoint} returned an unexpected payload: expected ${expectation}`,
  });
}

function json(method: string, body?: unknown): RequestInit {
  return { method, body: body === undefined ? undefined : JSON.stringify(body) };
}

export class HttpApiClient {
  async listGatewayConfigurations(): Promise<GatewayConfiguration[]> {
    const { status, body } = await requestRaw(`${BASE}/gateway-configurations`);
    if (!Array.isArray(body) || !body.every(isGatewayWithFlagsLike)) {
      throw malformedResponse(
        status,
        "GET /api/gateway-configurations",
        "a list of gateway configurations",
      );
    }
    return body.map(normalizeGateway);
  }

  async getGatewayConfiguration(id: string): Promise<GatewayConfiguration> {
    const { status, body } = await requestRaw(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}`,
    );
    if (!isGatewayWithFlagsLike(body)) {
      throw malformedResponse(
        status,
        "GET /api/gateway-configurations/{id}",
        "a gateway configuration",
      );
    }
    return normalizeGateway(body);
  }

  async createGatewayConfiguration(req: CreateGatewayConfigurationRequest): Promise<GatewayConfiguration> {
    return normalizeGateway(await request(`${BASE}/gateway-configurations`, json("POST", req)));
  }

  async updateGatewayConfiguration(
    id: string,
    req: UpdateGatewayConfigurationRequest,
  ): Promise<GatewayConfiguration> {
    return normalizeGateway(
      await request(`${BASE}/gateway-configurations/${encodeURIComponent(id)}`, json("PUT", req)),
    );
  }

  /**
   * Switches one gateway on or off; its credentials stay stored. 404 (unknown
   * gateway) and 400 surface as ApiError.
   */
  async setGatewayEnabled(id: string, enabled: boolean): Promise<GatewayConfiguration> {
    const { status, body } = await requestRaw(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}/enabled`,
      json("PATCH", { enabled }),
    );
    if (!isGatewayWithFlagsLike(body)) {
      throw malformedResponse(
        status,
        "PATCH /api/gateway-configurations/{id}/enabled",
        "a gateway configuration",
      );
    }
    return normalizeGateway(body);
  }

  /**
   * Every registered provider type with its server-configuration flag and the
   * credential fields it reads.
   */
  async fetchProviderTypes(): Promise<ProviderTypeInfo[]> {
    const { status, body } = await requestRaw(`${BASE}/provider-types`);
    if (!Array.isArray(body) || !body.every(isProviderTypeInfoLike)) {
      throw malformedResponse(status, "GET /api/provider-types", "a list of provider types");
    }
    return body.map(normalizeProviderType);
  }

  async deleteGatewayConfiguration(id: string): Promise<void> {
    await request<void>(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}`,
      json("DELETE"),
    );
  }

  listModels(providerType: string): Promise<ModelInfo[]> {
    return request(`${BASE}/models/${encodeURIComponent(providerType)}`);
  }

  /**
   * Lists models with credentials typed in a form; nothing is saved. With
   * `gatewayId`, that gateway's stored credentials are the base and the
   * non-blank `credentials` override them per key. 400 (missing credential,
   * type mismatch), 404 (unknown gateway) and 502 (provider failed) surface
   * as ApiError.
   */
  async previewModels(
    providerType: string,
    credentials: Credentials,
    gatewayId?: string,
    signal?: AbortSignal,
  ): Promise<ModelInfo[]> {
    const body: ModelPreviewRequest = { credentials, gatewayId: gatewayId ?? null };
    const { status, body: payload } = await requestRaw(
      `${BASE}/models/${encodeURIComponent(providerType)}/preview`,
      { ...json("POST", body), signal },
    );
    if (!Array.isArray(payload) || !payload.every(isModelInfoLike)) {
      throw malformedResponse(status, "POST /api/models/{providerType}/preview", "a list of models");
    }
    return payload as ModelInfo[];
  }

  /**
   * Every model known from every saved gateway plus the built-in Claude list.
   * The server caches it; `refresh` bypasses and refreshes that cache. A
   * gateway that cannot be listed carries an `error` instead of failing the call.
   */
  async fetchModelCatalog({ refresh = false }: ModelCatalogRequest = {}): Promise<ModelCatalog> {
    const url = refresh ? `${BASE}/models/catalog?refresh=true` : `${BASE}/models/catalog`;
    const { status, body } = await requestRaw(url);
    if (!isModelCatalogLike(body)) {
      throw malformedResponse(status, "GET /api/models/catalog", "a model catalog");
    }
    const payload = body as { groups: unknown[]; fetchedAt: string };
    return { groups: payload.groups.map(normalizeCatalogGroup), fetchedAt: payload.fetchedAt };
  }

  /**
   * Lists models using one gateway's own stored credentials. 404 (unknown
   * gateway) and 502 (provider failed) surface as ApiError.
   */
  listGatewayModels(id: string): Promise<ModelInfo[]> {
    return request(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}/models`,
    );
  }

  async getGatewayRoutingStatus(id: string): Promise<GatewayRoutingStatus> {
    const { status, body } = await requestRaw(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}/status`,
    );
    if (!isRoutingStatusLike(body)) {
      throw malformedResponse(
        status,
        "GET /api/gateway-configurations/{id}/status",
        "a gateway routing status",
      );
    }
    const payload = body as Omit<GatewayRoutingStatus, "detail"> & { detail?: string | null };
    return { ...payload, detail: payload.detail ?? null };
  }

  /**
   * Runs the Claude Code compatibility checks with the gateway's stored
   * credentials. 404 (unknown gateway) surfaces as ApiError.
   */
  async runGatewayCompatibility(id: string): Promise<GatewayCompatibilityResult> {
    const { status, body } = await requestRaw(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}/compatibility`,
      json("POST"),
    );
    if (!isCompatibilityResultLike(body)) {
      throw malformedResponse(
        status,
        "POST /api/gateway-configurations/{id}/compatibility",
        "a compatibility result",
      );
    }
    return body as GatewayCompatibilityResult;
  }

  /**
   * Creates an anthropic-api-key copy of an api-key gateway, placed last in
   * the priority order. 400 (wrong provider type) and 404 surface as ApiError.
   */
  async createClaudeCodeCopy(id: string): Promise<GatewayConfiguration> {
    const { status, body } = await requestRaw(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}/claude-code-copy`,
      json("POST"),
    );
    if (!isGatewayWithFlagsLike(body)) {
      throw malformedResponse(
        status,
        "POST /api/gateway-configurations/{id}/claude-code-copy",
        "a gateway configuration",
      );
    }
    return normalizeGateway(body);
  }

  async listRoutingHistory(limit = 50): Promise<RoutingHistoryEntry[]> {
    const { status, body } = await requestRaw(
      `${BASE}/routing-history?limit=${encodeURIComponent(String(limit))}`,
    );
    if (!Array.isArray(body) || !body.every(isRoutingHistoryEntryLike)) {
      throw malformedResponse(
        status,
        "GET /api/routing-history",
        "a list of routing history entries",
      );
    }
    return body as RoutingHistoryEntry[];
  }

  /**
   * Routes a conversation through the gateway priority chain. 400 (invalid
   * messages), 502 (every gateway failed) and 503 (no gateway configured)
   * surface as ApiError carrying the server's ProblemDetails.
   */
  async sendPrompt(req: PromptRequest): Promise<PromptResponse> {
    const { status, body } = await requestRaw(`${BASE}/prompts`, json("POST", req));
    if (!isPromptResponseLike(body)) {
      throw malformedResponse(status, "POST /api/prompts", "a prompt response");
    }
    return body as PromptResponse;
  }
}

export const apiClient = new HttpApiClient();
