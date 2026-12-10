/** Provider types the create form offers. */
export type ProviderType = "anthropic-subscription" | "anthropic-api-key" | "api-key";
export type EffortLevel = "low" | "medium" | "high" | "max";

export interface GatewayConfiguration {
  id: string;
  name: string;
  /**
   * Usually a ProviderType, but older rows may carry any string: the UI
   * displays it as-is and never narrows it.
   */
  providerType: string;
  priority: number;
  modelId: string;
  effortLevel: EffortLevel;
  ultraMode: boolean;
  /** The per-gateway switch. Older backends omit it; the client normalizes that to true. */
  enabled: boolean;
  /**
   * False when the server configuration (Gateways__EnabledProviderTypes)
   * turns this gateway's provider type off. Older backends omit it; the
   * client normalizes that to true.
   */
  providerTypeEnabled: boolean;
  /**
   * Names of the stored credentials (never values), in schema order then
   * alphabetical. Older backends omit it; the client normalizes that to [].
   */
  credentialKeys: string[];
  /**
   * The stored baseUrl credential (an address, not a secret); null when none.
   * Older backends omit it; the client normalizes that to null.
   */
  baseUrl: string | null;
  createdAt: string;
  updatedAt: string;
}

/** One credential a provider type reads, as the server declares it. */
export interface CredentialField {
  key: string;
  required: boolean;
  /** Secret values are masked; non-secret ones are addresses. */
  secret: boolean;
  example: string;
  description: string;
}

/** GET /api/provider-types item. */
export interface ProviderTypeInfo {
  providerType: string;
  /** False when the server configuration turns the type off. */
  enabled: boolean;
  /**
   * Credentials the type reads, in display order. Null when an older backend
   * omits the schema: the form then uses its built-in fallback.
   */
  credentials: CredentialField[] | null;
}

export interface ModelInfo {
  id: string;
  name: string;
  supportsUltraMode: boolean;
}

/**
 * One group of GET /api/models/catalog: a saved gateway's list ("gateway")
 * or the built-in Claude list ("built-in", always last).
 */
export interface ModelCatalogGroup {
  /** Usually "gateway" or "built-in"; displayed by its gateway name. */
  source: string;
  /** Null for the built-in group. */
  gatewayId: string | null;
  gatewayName: string | null;
  providerType: string;
  /** Empty when `error` is set. */
  models: ModelInfo[];
  /** Short, credential-free reason the gateway could not be listed. */
  error: string | null;
}

/** GET /api/models/catalog 200 response. */
export interface ModelCatalog {
  groups: ModelCatalogGroup[];
  /** ISO 8601. */
  fetchedAt: string;
}

export interface ModelCatalogRequest {
  /** True bypasses and refreshes the server cache. */
  refresh?: boolean;
}

export type Credentials = Record<string, string>;

/** "disabled": the gateway or its provider type is off; no probe was sent. */
export type RoutingStatus = "reachable" | "unreachable" | "unknown" | "disabled";

export interface GatewayRoutingStatus {
  gatewayId: string;
  providerType: string;
  status: RoutingStatus;
  checkedAt: string | null;
  /**
   * Short safe reason when not reachable (e.g. "HTTP 401: credentials
   * rejected"); null when reachable. Older backends omit the field; the
   * client normalizes that to null.
   */
  detail: string | null;
}

export type RoutingOutcome = "succeeded" | "failed";

export interface RoutingAttempt {
  /** 1-based position in the order the gateways were tried. */
  order: number;
  gatewayId: string;
  gatewayName: string;
  providerType: string;
  succeeded: boolean;
  failureMessage: string | null;
}

export interface RoutingHistoryEntry {
  id: string;
  /** ISO 8601 UTC. */
  occurredAt: string;
  outcome: RoutingOutcome;
  /** Null when the outcome is "failed". */
  servedByGatewayId: string | null;
  servedByGatewayName: string | null;
  modelUsed: string | null;
  tokensUsed: number | null;
  durationMs: number;
  /** In the order tried. */
  attempts: RoutingAttempt[];
}

export interface CreateGatewayConfigurationRequest {
  name: string;
  providerType: ProviderType;
  priority: number;
  modelId: string;
  effortLevel: EffortLevel;
  ultraMode: boolean;
  /** Omitted means enabled. */
  enabled?: boolean;
  credentials: Credentials;
}

export interface UpdateGatewayConfigurationRequest {
  name?: string;
  priority?: number;
  modelId?: string;
  effortLevel?: EffortLevel;
  ultraMode?: boolean;
  /** Omitted keeps the stored value. */
  enabled?: boolean;
  /** Per key: non-blank values set or replace that key; others are kept. */
  credentials?: Credentials;
  /** Stored keys to delete (applied before `credentials`). */
  removeCredentialKeys?: string[];
}

/** POST /api/models/{providerType}/preview body. */
export interface ModelPreviewRequest {
  credentials: Credentials;
  /** When set, that gateway's stored credentials are the base. */
  gatewayId: string | null;
}

export type PromptRole = "system" | "user" | "assistant";

export interface PromptMessage {
  role: PromptRole;
  content: string;
}

/** POST /api/prompts body. */
export interface PromptRequest {
  messages: PromptMessage[];
}

/** POST /api/prompts 200 response; 400 / 502 / 503 arrive as ProblemDetails. */
export interface PromptResponse {
  content: string;
  modelUsed: string;
  tokensUsed: number;
  /** Name of the gateway that answered. Absent on older backends. */
  servedByGatewayName?: string;
  /** Gateways tried, including the one that answered. Absent on older backends. */
  attempts?: number;
  /** Routing history entry for this prompt; null when recording failed. Absent on older backends. */
  historyEntryId?: string | null;
}

export type CompatibilityCheckId = "openai-chat" | "anthropic-messages" | "anthropic-stream";
export type CompatibilityOutcome = "passed" | "failed" | "skipped";
export type ClaudeCodeVerdict = "ready" | "convertible" | "unsupported" | "claude-code-only";

export interface CompatibilityCheck {
  /** Usually a CompatibilityCheckId; displayed by its label. */
  id: string;
  label: string;
  outcome: CompatibilityOutcome;
  /** Null when no response arrived (network error, timeout, skipped). */
  httpStatus: number | null;
  /** 0 when skipped. */
  durationMs: number;
  detail: string | null;
}

/** POST /api/gateway-configurations/{id}/compatibility 200 response. */
export interface GatewayCompatibilityResult {
  gatewayId: string;
  gatewayName: string;
  providerType: string;
  /** The base URL the checks used; null when it could not be resolved. */
  baseUrl: string | null;
  modelId: string;
  /** ISO 8601 UTC. */
  checkedAt: string;
  checks: CompatibilityCheck[];
  claudeCode: {
    verdict: ClaudeCodeVerdict;
    message: string;
  };
}

/** GET /api/setup/status. */
export interface SetupStatus {
  setupRequired: boolean;
  /**
   * True while the server still accepts the configured GATEWAY_API_KEY.
   * Older backends omit it; the client normalizes that to false.
   */
  legacyApiKeyConfigured: boolean;
}

/** A managed API key as listed; the secret itself is never returned again. */
export interface ApiKey {
  id: string;
  name: string;
  /** First 8 characters of the secret part, for display as `aigw_{prefix}…`. */
  prefix: string;
  /** ISO 8601 UTC. */
  createdAt: string;
  lastUsedAt: string | null;
  revokedAt: string | null;
}

/** A freshly created key: the only response that carries the full secret. */
export interface CreatedApiKey extends ApiKey {
  key: string;
}

/** POST /api/setup body. */
export interface SetupRequest {
  setupCode: string;
  username: string;
  password: string;
}

/** POST /api/setup 200 response. */
export interface SetupResult {
  username: string;
  apiKey: CreatedApiKey;
}

/** POST /api/auth/login body. */
export interface LoginRequest {
  username: string;
  password: string;
}

/** GET /api/auth/me and POST /api/auth/login 200 response. */
export interface CurrentUser {
  username: string;
}

/** PUT /api/auth/password body. */
export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface ProblemDetails {
  status?: number;
  title?: string;
  detail?: string;
  type?: string;
  instance?: string;
  /** ASP.NET MVC validation shape: property name -> error messages. */
  errors?: Record<string, string[]>;
}
