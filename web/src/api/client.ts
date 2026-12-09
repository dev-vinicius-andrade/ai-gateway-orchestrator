import type {
  CreateGatewayConfigurationRequest,
  GatewayConfiguration,
  GatewayRoutingStatus,
  ModelInfo,
  ProblemDetails,
  PromptRequest,
  PromptResponse,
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

function isStringOrNull(value: unknown): boolean {
  return value === null || typeof value === "string";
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
      candidate.status === "unknown") &&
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
    if (!Array.isArray(body) || !body.every(isGatewayLike)) {
      throw malformedResponse(
        status,
        "GET /api/gateway-configurations",
        "a list of gateway configurations",
      );
    }
    return body as GatewayConfiguration[];
  }

  async getGatewayConfiguration(id: string): Promise<GatewayConfiguration> {
    const { status, body } = await requestRaw(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}`,
    );
    if (!isGatewayLike(body)) {
      throw malformedResponse(
        status,
        "GET /api/gateway-configurations/{id}",
        "a gateway configuration",
      );
    }
    return body as GatewayConfiguration;
  }

  createGatewayConfiguration(req: CreateGatewayConfigurationRequest): Promise<GatewayConfiguration> {
    return request(`${BASE}/gateway-configurations`, json("POST", req));
  }

  updateGatewayConfiguration(
    id: string,
    req: UpdateGatewayConfigurationRequest,
  ): Promise<GatewayConfiguration> {
    return request(
      `${BASE}/gateway-configurations/${encodeURIComponent(id)}`,
      json("PUT", req),
    );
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
