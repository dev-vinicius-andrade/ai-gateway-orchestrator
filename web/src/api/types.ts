export type ProviderType = "anthropic-subscription" | "api-key";
export type EffortLevel = "low" | "medium" | "high" | "max";

export interface GatewayConfiguration {
  id: string;
  name: string;
  providerType: ProviderType;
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

export interface ProblemDetails {
  status?: number;
  title?: string;
  detail?: string;
  type?: string;
  instance?: string;
  /** ASP.NET MVC validation shape: property name -> error messages. */
  errors?: Record<string, string[]>;
}
