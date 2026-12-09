import type { Credentials, EffortLevel, ProviderType } from "../../api/types";
import { gatewayFormContent as content } from "./content";

export const EFFORT_LEVELS: readonly EffortLevel[] = ["low", "medium", "high", "max"];
export const PROVIDER_TYPES: readonly ProviderType[] = ["anthropic-subscription", "api-key"];

export type GatewayFormField =
  | "name"
  | "priority"
  | "modelId"
  | "effortLevel"
  | "providerType";

export type GatewayFormErrors = Partial<Record<GatewayFormField, string>>;

export interface GatewayFormValues {
  name: string;
  providerType: ProviderType;
  /** Kept as text so invalid input can be surfaced to the user. */
  priority: string;
  modelId: string;
  effortLevel: EffortLevel;
  ultraMode: boolean;
  credentials: Credentials;
}

export function makeInitialValues(): GatewayFormValues {
  return {
    name: "",
    providerType: "anthropic-subscription",
    priority: "1",
    modelId: "",
    effortLevel: "medium",
    ultraMode: false,
    credentials: {},
  };
}

export function valuesFromConfig(config: {
  providerType: ProviderType;
  name: string;
  priority: number;
  modelId: string;
  effortLevel: EffortLevel;
  ultraMode: boolean;
}): GatewayFormValues {
  return {
    name: config.name,
    providerType: config.providerType,
    priority: String(config.priority),
    modelId: config.modelId,
    effortLevel: config.effortLevel,
    ultraMode: config.ultraMode,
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

export function validateGatewayForm(values: GatewayFormValues): GatewayFormErrors {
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
  if (!PROVIDER_TYPES.includes(values.providerType)) {
    errors.providerType = content.validation.providerInvalid;
  }

  return errors;
}
