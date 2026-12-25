import type { Credentials, EffortLevel, ModelMapping, ProviderType } from "../../api/types";
import { gatewayFormContent as content } from "./content";

export const EFFORT_LEVELS: readonly EffortLevel[] = ["low", "medium", "high", "max"];
export const PROVIDER_TYPES: readonly ProviderType[] = ["anthropic-subscription", "anthropic-api-key", "api-key"];

export type GatewayFormField =
  | "name"
  | "priority"
  | "modelId"
  | "fallbackModelIds"
  | "modelMappings"
  | "mappingDraft"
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
  /** Ordered fallback models, tried on this gateway after `modelId`. */
  fallbackModelIds: string[];
  /** Ordered model mappings; the first match wins. */
  modelMappings: ModelMapping[];
  /** Text in the mapping add row: never sent, and it blocks submit until added or cleared. */
  mappingDraft: ModelMapping;
  effortLevel: EffortLevel;
  ultraMode: boolean;
  /** The per-gateway switch; new gateways start on. */
  enabled: boolean;
  /** Free key/value rows ("Add credential"). */
  credentials: Credentials;
  /** Values typed in the schema rows, by key; kept across type switches. */
  schemaCredentials: Credentials;
  /** Edit form: stored keys marked for removal on save. */
  removeCredentialKeys: string[];
}

export function isProviderType(value: string): value is ProviderType {
  return (PROVIDER_TYPES as readonly string[]).includes(value);
}

/** Default priority for a new gateway: after the lowest-priority one. */
export function nextDefaultPriority(configs: readonly { priority: number }[]): number {
  return configs.reduce((highest, config) => Math.max(highest, config.priority), 0) + 1;
}

export const EMPTY_MAPPING: ModelMapping = { match: "", modelId: "" };

export function makeInitialValues(priority = 1): GatewayFormValues {
  return {
    name: "",
    providerType: "anthropic-subscription",
    priority: String(priority),
    modelId: "",
    fallbackModelIds: [],
    modelMappings: [],
    mappingDraft: EMPTY_MAPPING,
    effortLevel: "medium",
    ultraMode: false,
    enabled: true,
    credentials: {},
    schemaCredentials: {},
    removeCredentialKeys: [],
  };
}

/** Stored credential values the edit form shows: only baseUrl, never a secret. */
export function prefilledCredentials(config: { baseUrl?: string | null }): Credentials {
  return config.baseUrl ? { baseUrl: config.baseUrl } : {};
}

export function valuesFromConfig(config: {
  providerType: string;
  name: string;
  priority: number;
  modelId: string;
  fallbackModelIds?: readonly string[] | null;
  modelMappings?: readonly ModelMapping[] | null;
  effortLevel: EffortLevel;
  ultraMode: boolean;
  enabled: boolean;
  baseUrl?: string | null;
}): GatewayFormValues {
  return {
    name: config.name,
    providerType: config.providerType,
    priority: String(config.priority),
    modelId: config.modelId,
    fallbackModelIds: [...(config.fallbackModelIds ?? [])],
    modelMappings: [...(config.modelMappings ?? [])],
    mappingDraft: EMPTY_MAPPING,
    effortLevel: config.effortLevel,
    ultraMode: config.ultraMode,
    enabled: config.enabled,
    // Secrets are write-only: only the stored baseUrl (an address) is shown.
    credentials: {},
    schemaCredentials: prefilledCredentials(config),
    removeCredentialKeys: [],
  };
}

/** Server limits on the fallback list. */
export const MAX_FALLBACK_MODELS = 10;
export const MAX_MODEL_ID_LENGTH = 256;

const sameModel = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase();

/** Why one entry cannot be in the list next to `others`, or undefined. */
function fallbackEntryError(entry: string, others: readonly string[], primary: string): string | undefined {
  const messages = content.validation.fallback;
  if (entry.trim() === "") return messages.blank;
  if (entry.trim().length > MAX_MODEL_ID_LENGTH) return messages.tooLong(MAX_MODEL_ID_LENGTH);
  if (primary.trim() !== "" && sameModel(entry, primary)) return messages.samePrimary(entry.trim());
  if (others.some((other) => sameModel(entry, other))) return messages.duplicate(entry.trim());
  return undefined;
}

/** Why `candidate` cannot be added to `list`, or undefined when it can. */
export function fallbackCandidateError(candidate: string, list: readonly string[], primary: string): string | undefined {
  if (list.length >= MAX_FALLBACK_MODELS) return content.validation.fallback.tooMany(MAX_FALLBACK_MODELS);
  return fallbackEntryError(candidate, list, primary);
}

/** The first problem of the whole list (mirrors the server), or undefined. */
export function fallbackListError(list: readonly string[], primary: string): string | undefined {
  if (list.length > MAX_FALLBACK_MODELS) return content.validation.fallback.tooMany(MAX_FALLBACK_MODELS);
  for (const [index, entry] of list.entries()) {
    const error = fallbackEntryError(entry, list.slice(0, index), primary);
    if (error !== undefined) return error;
  }
  return undefined;
}

/** Server limits on the model mappings. */
export const MAX_MODEL_MAPPINGS = 10;
export const MAX_MAPPING_MATCH_LENGTH = 64;

/** A mapping problem and the add-row input it belongs to. */
export interface MappingError {
  field: keyof ModelMapping;
  message: string;
}

/** Why one mapping cannot be in the list next to `others`, or undefined. */
function mappingEntryError(entry: ModelMapping, others: readonly ModelMapping[]): MappingError | undefined {
  const messages = content.validation.mapping;
  const match = entry.match.trim();
  const modelId = entry.modelId.trim();
  if (match === "") return { field: "match", message: messages.matchBlank };
  if (match.length > MAX_MAPPING_MATCH_LENGTH) {
    return { field: "match", message: messages.matchTooLong(MAX_MAPPING_MATCH_LENGTH) };
  }
  if (others.some((other) => sameModel(match, other.match))) {
    return { field: "match", message: messages.duplicate(match) };
  }
  if (modelId === "") return { field: "modelId", message: messages.modelBlank };
  if (modelId.length > MAX_MODEL_ID_LENGTH) {
    return { field: "modelId", message: messages.modelTooLong(MAX_MODEL_ID_LENGTH) };
  }
  return undefined;
}

/** Why `candidate` cannot be added to `list`, or undefined when it can. */
export function mappingCandidateError(candidate: ModelMapping, list: readonly ModelMapping[]): MappingError | undefined {
  if (list.length >= MAX_MODEL_MAPPINGS) {
    return { field: "match", message: content.validation.mapping.tooMany(MAX_MODEL_MAPPINGS) };
  }
  return mappingEntryError(candidate, list);
}

/** The first problem of the whole list (mirrors the server), or undefined. */
export function mappingListError(list: readonly ModelMapping[]): string | undefined {
  if (list.length > MAX_MODEL_MAPPINGS) return content.validation.mapping.tooMany(MAX_MODEL_MAPPINGS);
  for (const [index, entry] of list.entries()) {
    const error = mappingEntryError(entry, list.slice(0, index));
    if (error !== undefined) return error.message;
  }
  return undefined;
}

function hasPendingMapping(draft: ModelMapping): boolean {
  return draft.match.trim() !== "" || draft.modelId.trim() !== "";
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
  const fallbackError = fallbackListError(values.fallbackModelIds, values.modelId);
  if (fallbackError !== undefined) errors.fallbackModelIds = fallbackError;
  const mappingError = mappingListError(values.modelMappings);
  if (mappingError !== undefined) errors.modelMappings = mappingError;
  if (hasPendingMapping(values.mappingDraft)) errors.mappingDraft = content.validation.mapping.pending;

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
