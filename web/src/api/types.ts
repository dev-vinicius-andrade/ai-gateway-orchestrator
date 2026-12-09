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
  createdAt: string;
  updatedAt: string;
}

export interface ModelInfo {
  id: string;
  name: string;
  supportsUltraMode: boolean;
}

export type Credentials = Record<string, string>;

export type RoutingStatus = "reachable" | "unreachable" | "unknown";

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
  credentials: Credentials;
}

export interface UpdateGatewayConfigurationRequest {
  name?: string;
  priority?: number;
  modelId?: string;
  effortLevel?: EffortLevel;
  ultraMode?: boolean;
  credentials?: Credentials;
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

export interface ProblemDetails {
  status?: number;
  title?: string;
  detail?: string;
  type?: string;
  instance?: string;
  /** ASP.NET MVC validation shape: property name -> error messages. */
  errors?: Record<string, string[]>;
}
