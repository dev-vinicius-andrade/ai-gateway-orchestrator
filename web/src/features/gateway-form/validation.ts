import type { Credentials, EffortLevel, ProviderType } from "../../api/types";
import { gatewayFormContent as content } from "./content";

export const EFFORT_LEVELS: readonly EffortLevel[] = ["low", "medium", "high", "max"];
export const PROVIDER_TYPES: readonly ProviderType[] = ["anthropic-subscription", "anthropic-api-key", "api-key"];

export type GatewayFormField =
  | "name"
  | "priority"
  | "modelId"
  | "effortLevel"
  | "providerType";

export type GatewayFormErrors = Partial<Record<GatewayFormField, string>>;

export interface GatewayFormValues {
  name: string;
  /** A ProviderType on create; edit keeps whatever the stored row carries. */
  providerType: string;
  /** Kept as text so invalid input can be surfaced to the user. */
  priority: string;
  modelId: string;
  effortLevel: EffortLevel;
  ultraMode: boolean;
  /** The per-gateway switch; new gateways start on. */
  enabled: boolean;
  credentials: Credentials;
}

export function isProviderType(value: string): value is ProviderType {
  return (PROVIDER_TYPES as readonly string[]).includes(value);
}

/** Default priority for a new gateway: after the lowest-priority one. */
export function nextDefaultPriority(configs: readonly { priority: number }[]): number {
  return configs.reduce((highest, config) => Math.max(highest, config.priority), 0) + 1;
}

export function makeInitialValues(priority = 1): GatewayFormValues {
  return {
    name: "",
    providerType: "anthropic-subscription",
    priority: String(priority),
    modelId: "",
    effortLevel: "medium",
    ultraMode: false,
    enabled: true,
    credentials: {},
  };
}

export function valuesFromConfig(config: {
  providerType: string;
  name: string;
  priority: number;
  modelId: string;
  effortLevel: EffortLevel;
  ultraMode: boolean;
  enabled: boolean;
}): GatewayFormValues {
  return {
    name: config.name,
    providerType: config.providerType,
    priority: String(config.priority),
    modelId: config.modelId,
    effortLevel: config.effortLevel,
    ultraMode: config.ultraMode,
    enabled: config.enabled,
    // Credentials are write-only: never prefill from the server.
    credentials: {},
  };
}

export interface CredentialRowIssues {
  incomplete: number;
  duplicateKeys: number;
}

/**
 * Error for the credentials editor, or undefined when every row can travel.
 * Any issue blocks submit; incomplete rows are reported first.
 */
export function credentialRowsError(issues: CredentialRowIssues): string | undefined {
  if (issues.incomplete > 0) return content.credentialRowIncomplete;
  if (issues.duplicateKeys > 0) return content.credentialKeyDuplicate;
  return undefined;
}

export interface GatewayFormValidationOptions {
  /** Edit mode: providerType is read-only, so an unknown stored value is not an error. */
  providerLocked?: boolean;
}

export function validateGatewayForm(
  values: GatewayFormValues,
  { providerLocked = false }: GatewayFormValidationOptions = {},
): GatewayFormErrors {
  const errors: GatewayFormErrors = {};

  if (values.name.trim() === "") errors.name = content.validation.nameRequired;
  if (values.modelId.trim() === "") errors.modelId = content.validation.modelRequired;

  const priority = Number(values.priority);
  if (values.priority.trim() === "" || !Number.isInteger(priority) || priority < 1) {
    errors.priority = content.validation.priorityInteger;
  }

  if (!EFFORT_LEVELS.includes(values.effortLevel)) {
    errors.effortLevel = content.validation.effortInvalid;
  }
  if (!providerLocked && !isProviderType(values.providerType)) {
    errors.providerType = content.validation.providerInvalid;
  }

  return errors;
}
