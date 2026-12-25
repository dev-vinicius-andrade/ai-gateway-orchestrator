import type {
  ApiKey,
  ChangePasswordRequest,
  CreatedApiKey,
  CurrentUser,
  LoginRequest,
  SetupRequest,
  SetupResult,
  SetupStatus,
  CreateGatewayConfigurationRequest,
  CredentialField,
  EventsQuery,
  GatewayHealth,
  RelayEvent,
  SessionSummary,
  Credentials,
  ModelPreviewRequest,
  GatewayCompatibilityResult,
  GatewayConfiguration,
  GatewayRoutingStatus,
  ModelCatalog,
  ModelCatalogGroup,
  ModelCatalogRequest,
  ModelInfo,
  ModelMapping,
  ProblemDetails,
  PromptRequest,
  PromptResponse,
  ProviderTypeInfo,
  RoutingHistoryEntry,
  UpdateGatewayConfigurationRequest,
  UsageReport,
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

function isModelMappingLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return typeof candidate.match === "string" && typeof candidate.modelId === "string";
}

function isModelMappingsOrMissing(value: unknown): boolean {
  return value === undefined || value === null || (Array.isArray(value) && value.every(isModelMappingLike));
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
    (candidate.fallbackModelIds === undefined || candidate.fallbackModelIds === null || isStringArray(candidate.fallbackModelIds)) &&
    isModelMappingsOrMissing(candidate.modelMappings) &&
    (candidate.baseUrl === undefined || isStringOrNull(candidate.baseUrl)) &&
    (candidate.health === undefined || candidate.health === null || isGatewayHealthLike(candidate.health))
  );
}

function isNumberOrNull(value: unknown): boolean {
  return value === null || typeof value === "number";
}

function isGatewayHealthLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    (candidate.state === "up" || candidate.state === "down" || candidate.state === "trial") &&
    isStringOrNull(candidate.downUntil) &&
    typeof candidate.consecutiveFailures === "number" &&
    typeof candidate.tripCount === "number" &&
    (candidate.maxTrips === undefined || typeof candidate.maxTrips === "number") &&
    isStringOrNull(candidate.lastFailureAt) &&
    isStringOrNull(candidate.lastFailureReason) &&
    isStringOrNull(candidate.lastSuccessAt)
  );
}

function isRelayEventLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.id === "string" &&
    isStringNullOrMissing(candidate.requestId) &&
    (candidate.sessionKey === undefined || typeof candidate.sessionKey === "string") &&
    typeof candidate.occurredAt === "string" &&
    typeof candidate.kind === "string" &&
    isStringNullOrMissing(candidate.gatewayId) &&
    isStringNullOrMissing(candidate.gatewayName) &&
    isStringNullOrMissing(candidate.detail) &&
    isStringNullOrMissing(candidate.model) &&
    (candidate.inputTokens === undefined || isNumberOrNull(candidate.inputTokens)) &&
    (candidate.outputTokens === undefined || isNumberOrNull(candidate.outputTokens)) &&
    isStringNullOrMissing(candidate.promptPreview)
  );
}

/** Missing nullable fields become null; unknown extra fields are dropped. */
function toRelayEvent(value: unknown): RelayEvent {
  const payload = value as Partial<RelayEvent> & Pick<RelayEvent, "id" | "occurredAt" | "kind">;
  return {
    id: payload.id,
    requestId: payload.requestId ?? null,
    ...(payload.sessionKey === undefined ? {} : { sessionKey: payload.sessionKey }),
    occurredAt: payload.occurredAt,
    kind: payload.kind,
    gatewayId: payload.gatewayId ?? null,
    gatewayName: payload.gatewayName ?? null,
    detail: payload.detail ?? null,
    model: payload.model ?? null,
    inputTokens: payload.inputTokens ?? null,
    outputTokens: payload.outputTokens ?? null,
    promptPreview: payload.promptPreview ?? null,
  };
}

function isSessionSummaryLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.sessionKey === "string" &&
    typeof candidate.firstSeenAt === "string" &&
    typeof candidate.lastActivityAt === "string" &&
    typeof candidate.requests === "number" &&
    typeof candidate.failedRequests === "number" &&
    typeof candidate.switches === "number" &&
    typeof candidate.takeovers === "number" &&
    isStringNullOrMissing(candidate.lastGatewayName) &&
    isStringNullOrMissing(candidate.lastPromptPreview)
  );
}

function toSessionSummary(value: unknown): SessionSummary {
  const payload = value as SessionSummary;
  return {
    sessionKey: payload.sessionKey,
    firstSeenAt: payload.firstSeenAt,
    lastActivityAt: payload.lastActivityAt,
    requests: payload.requests,
    failedRequests: payload.failedRequests,
    switches: payload.switches,
    takeovers: payload.takeovers,
    lastGatewayName: payload.lastGatewayName ?? null,
    lastPromptPreview: payload.lastPromptPreview ?? null,
  };
}

function eventsQueryString({ after, limit }: EventsQuery): string {
  const params = new URLSearchParams();
  if (after !== undefined) params.set("after", after);
  if (limit !== undefined) params.set("limit", String(limit));
  const query = params.toString();
  return query === "" ? "" : `?${query}`;
}

type GatewayPayload = Omit<
  GatewayConfiguration,
  "enabled" | "providerTypeEnabled" | "credentialKeys" | "baseUrl" | "fallbackModelIds" | "modelMappings"
> & {
  fallbackModelIds?: string[] | null;
  modelMappings?: ModelMapping[] | null;
  enabled?: boolean;
  providerTypeEnabled?: boolean;
  credentialKeys?: string[];
  baseUrl?: string | null;
  health?: GatewayHealth | null;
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
    fallbackModelIds: payload.fallbackModelIds ?? [],
    modelMappings: payload.modelMappings ?? [],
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
    isStringOrNull(candidate.failureMessage) &&
    (candidate.modelId === undefined || isStringOrNull(candidate.modelId))
  );
}

/** Older backends omit the input and cache tokens and the attempt's model. */
function normalizeHistoryEntry(entry: RoutingHistoryEntry): RoutingHistoryEntry {
  return {
    ...entry,
    inputTokens: entry.inputTokens ?? null,
    cacheReadTokens: entry.cacheReadTokens ?? null,
    cacheWriteTokens: entry.cacheWriteTokens ?? null,
    attempts: entry.attempts.map((attempt) => ({ ...attempt, modelId: attempt.modelId ?? null })),
  };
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
    isNumberNullOrMissing(candidate.inputTokens) &&
    isNumberNullOrMissing(candidate.cacheReadTokens) &&
    isNumberNullOrMissing(candidate.cacheWriteTokens) &&
    typeof candidate.durationMs === "number" &&
    Array.isArray(candidate.attempts) &&
    candidate.attempts.every(isRoutingAttemptLike)
  );
}

function isNumberNullOrMissing(value: unknown): boolean {
  return value === undefined || isNumberOrNull(value);
}

function hasUsageTotals(candidate: Record<string, unknown>): boolean {
  return (
    typeof candidate.requests === "number" &&
    typeof candidate.inputTokens === "number" &&
    typeof candidate.cacheReadTokens === "number" &&
    typeof candidate.cacheWriteTokens === "number" &&
    typeof candidate.outputTokens === "number"
  );
}

function isModelUsageLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return typeof candidate.modelId === "string" && hasUsageTotals(candidate);
}

function isGatewayUsageLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.gatewayId === "string" &&
    typeof candidate.gatewayName === "string" &&
    hasUsageTotals(candidate) &&
    Array.isArray(candidate.models) &&
    candidate.models.every(isModelUsageLike)
  );
}

function isUsageReportLike(value: unknown): value is UsageReport {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.days === "number" &&
    typeof candidate.from === "string" &&
    typeof candidate.to === "string" &&
    Array.isArray(candidate.gateways) &&
    candidate.gateways.every(isGatewayUsageLike)
  );
}

function isRoutingStatusLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    (candidate.status === "reachable" ||
      candidate.status === "unreachable" ||
      candidate.status === "unknown" ||
      candidate.status === "disabled" ||
      candidate.status === "down") &&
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

function isSetupStatusLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.setupRequired === "boolean" &&
    isBooleanOrMissing(candidate.legacyApiKeyConfigured)
  );
}

function isCurrentUserLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  return typeof (value as Record<string, unknown>).username === "string";
}

function isApiKeyLike(value: unknown): boolean {
  if (value === null || typeof value !== "object") return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.id === "string" &&
    typeof candidate.name === "string" &&
    typeof candidate.prefix === "string" &&
    typeof candidate.createdAt === "string" &&
    isStringOrNull(candidate.lastUsedAt) &&
    isStringOrNull(candidate.revokedAt)
  );
}

function isCreatedApiKeyLike(value: unknown): boolean {
  return isApiKeyLike(value) && typeof (value as Record<string, unknown>).key === "string";
}

function isSetupResultLike(value: unknown): boolean {
  return isCurrentUserLike(value) && isCreatedApiKeyLike((value as Record<string, unknown>).apiKey);
}

/** Keeps only the contract's fields so no unexpected secret lingers in a listed key. */
function toApiKey(value: unknown): ApiKey {
  const { id, name, prefix, createdAt, lastUsedAt, revokedAt } = value as ApiKey;
  return { id, name, prefix, createdAt, lastUsedAt, revokedAt };
}

function toCreatedApiKey(value: unknown): CreatedApiKey {
  return { ...toApiKey(value), key: (value as CreatedApiKey).key };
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

export type UnauthorizedListener = () => void;

const unauthorizedListeners = new Set<UnauthorizedListener>();

/**
 * Subscribes to 401 answers that mean the session ended. Login and setup
 * answer 401 / 400 for wrong input, so they never notify. Returns the
 * unsubscribe function.
 */
export function onUnauthorized(listener: UnauthorizedListener): () => void {
  unauthorizedListeners.add(listener);
  return () => {
    unauthorizedListeners.delete(listener);
  };
}

const ENDPOINTS_WITHOUT_SESSION = new Set([`${BASE}/auth/login`, `${BASE}/setup`]);

function notifyUnauthorized(url: string): void {
  if (ENDPOINTS_WITHOUT_SESSION.has(url)) return;
  for (const listener of [...unauthorizedListeners]) listener();
}

async function requestRaw(
  url: string,
  init?: RequestInit,
): Promise<{ status: number; body: unknown }> {
  const headers = new Headers(init?.headers);
  if (init?.body !== undefined) headers.set("Content-Type", "application/json");

  const response = await fetch(url, { ...init, headers, credentials: "same-origin" });

  if (!response.ok) {
    const error = new ApiError(response.status, await parseProblem(response));
    if (response.status === 401) notifyUnauthorized(url);
    throw error;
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
    return (body as RoutingHistoryEntry[]).map(normalizeHistoryEntry);
  }

  /** Token usage per gateway over the last `days` UTC days (1 to 90), today included. */
  async getUsage(days: number): Promise<UsageReport> {
    const { status, body } = await requestRaw(`${BASE}/usage?days=${encodeURIComponent(String(days))}`);
    if (!isUsageReportLike(body)) {
      throw malformedResponse(status, "GET /api/usage", "a usage report per gateway");
    }
    return body;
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

  /** Anonymous: whether first-run setup is pending and the legacy key is still set. */
  async getSetupStatus(): Promise<SetupStatus> {
    const { status, body } = await requestRaw(`${BASE}/setup/status`);
    if (!isSetupStatusLike(body)) {
      throw malformedResponse(status, "GET /api/setup/status", "a setup status");
    }
    const payload = body as { setupRequired: boolean; legacyApiKeyConfigured?: boolean };
    return {
      setupRequired: payload.setupRequired,
      legacyApiKeyConfigured: payload.legacyApiKeyConfigured ?? false,
    };
  }

  /**
   * Creates the admin with the one-time setup code and signs them in. The
   * response carries the first API key, the only time its secret is sent.
   * 400 (wrong code, invalid input) and 409 (already set up) surface as ApiError.
   */
  async completeSetup(req: SetupRequest): Promise<SetupResult> {
    const { status, body } = await requestRaw(`${BASE}/setup`, json("POST", req));
    if (!isSetupResultLike(body)) {
      throw malformedResponse(status, "POST /api/setup", "the admin and the first API key");
    }
    const payload = body as SetupResult;
    return { username: payload.username, apiKey: toCreatedApiKey(payload.apiKey) };
  }

  /** 401 (wrong username or password) and 409 (setup required) surface as ApiError. */
  async login(req: LoginRequest): Promise<CurrentUser> {
    const { status, body } = await requestRaw(`${BASE}/auth/login`, json("POST", req));
    if (!isCurrentUserLike(body)) {
      throw malformedResponse(status, "POST /api/auth/login", "the signed-in user");
    }
    return { username: (body as CurrentUser).username };
  }

  async logout(): Promise<void> {
    await requestRaw(`${BASE}/auth/logout`, json("POST"));
  }

  /** The signed-in admin; 401 when there is no session. */
  async getCurrentUser(): Promise<CurrentUser> {
    const { status, body } = await requestRaw(`${BASE}/auth/me`);
    if (!isCurrentUserLike(body)) {
      throw malformedResponse(status, "GET /api/auth/me", "the signed-in user");
    }
    return { username: (body as CurrentUser).username };
  }

  /** 400 (wrong current password, invalid new one) surfaces as ApiError. */
  async changePassword(req: ChangePasswordRequest): Promise<void> {
    await requestRaw(`${BASE}/auth/password`, json("PUT", req));
  }

  /** Brings a down gateway back now by clearing its health record. 404 surfaces as ApiError. */
  async resetGatewayHealth(id: string): Promise<void> {
    await requestRaw(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}/health/reset`,
      json("POST"),
    );
  }

  /** Claude Code sessions seen by the relay, newest activity first. */
  async listSessions(limit = 50): Promise<SessionSummary[]> {
    const { status, body } = await requestRaw(
      `${BASE}/sessions?limit=${encodeURIComponent(String(limit))}`,
    );
    if (!Array.isArray(body) || !body.every(isSessionSummaryLike)) {
      throw malformedResponse(status, "GET /api/sessions", "a list of sessions");
    }
    return body.map(toSessionSummary);
  }

  /** One session's events, oldest first; `after` returns only newer ones (polling). */
  async listSessionEvents(sessionKey: string, query: EventsQuery = {}): Promise<RelayEvent[]> {
    const { status, body } = await requestRaw(
      `${BASE}/sessions/${encodeURIComponent(sessionKey)}/events${eventsQueryString(query)}`,
    );
    if (!Array.isArray(body) || !body.every(isRelayEventLike)) {
      throw malformedResponse(status, "GET /api/sessions/{sessionKey}/events", "a list of relay events");
    }
    return body.map(toRelayEvent);
  }

  /** The latest events across every session. */
  async listRecentEvents(query: EventsQuery = {}): Promise<RelayEvent[]> {
    const { status, body } = await requestRaw(`${BASE}/events/recent${eventsQueryString(query)}`);
    if (!Array.isArray(body) || !body.every(isRelayEventLike)) {
      throw malformedResponse(status, "GET /api/events/recent", "a list of relay events");
    }
    return body.map(toRelayEvent);
  }

  /** Every key, newest first, revoked ones included. */
  async listApiKeys(): Promise<ApiKey[]> {
    const { status, body } = await requestRaw(`${BASE}/api-keys`);
    if (!Array.isArray(body) || !body.every(isApiKeyLike)) {
      throw malformedResponse(status, "GET /api/api-keys", "a list of API keys");
    }
    return body.map(toApiKey);
  }

  /** The response is the only place the full key appears. 400 (invalid name) surfaces as ApiError. */
  async createApiKey(name: string): Promise<CreatedApiKey> {
    const { status, body } = await requestRaw(`${BASE}/api-keys`, json("POST", { name }));
    if (!isCreatedApiKeyLike(body)) {
      throw malformedResponse(status, "POST /api/api-keys", "the created API key");
    }
    return toCreatedApiKey(body);
  }

  /** Idempotent; 404 (unknown key) surfaces as ApiError. */
  async revokeApiKey(id: string): Promise<void> {
    await requestRaw(`${BASE}/api-keys/${encodeURIComponent(id)}`, json("DELETE"));
  }
}

export const apiClient = new HttpApiClient();
