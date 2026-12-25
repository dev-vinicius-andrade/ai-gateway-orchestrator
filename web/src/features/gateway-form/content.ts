/** "a", "a and b", "a, b and c". */
function joinKeys(keys: readonly string[]): string {
  if (keys.length <= 1) return keys.join("");
  return `${keys.slice(0, -1).join(", ")} and ${keys[keys.length - 1]}`;
}

/**
 * UI copy for the gateway create/edit forms, kept local to this feature.
 */
export const gatewayFormContent = {
  newPageTitle: "New gateway",
  editPageTitle: "Edit gateway",
  editPriorityContext: (name: string, priority: number) =>
    `Editing ${name} — priority ${priority} in the routing order.`,
  nameLabel: "Name",
  namePlaceholder: "e.g. Anthropic subscription",
  providerTypeLabel: "Provider type",
  providerTypeLockedHint:
    "Provider type cannot be changed after creation.",
  providerTypeDisabledOnServer: (type: string) => `${type} (disabled on server)`,
  priorityLabel: "Priority",
  priorityHint: "1 is the highest priority; whole numbers only.",
  modelLabel: "Model",
  modelLoadingLabel: "Loading models",
  /** Placeholder example of the model input per provider type; unknown types get none. */
  modelExamples: {
    "anthropic-subscription": "claude-fable-5-2",
    "anthropic-api-key": "claude-opus-5-5",
    "api-key": "gpt-4o-mini",
  } as Readonly<Record<string, string>>,
  modelRefreshLabel: "Refresh",
  modelListboxLabel: "Models",
  modelCredentialsGroupLabel: "From these credentials",
  modelBuiltInGroupLabel: "Built-in Claude models",
  modelGatewayGroupLabel: (gatewayName: string, providerType: string) => `${gatewayName} (${providerType})`,
  modelUltraTag: "ultra",
  modelListLoading: "Loading models…",
  modelNoMatch: (typed: string) => `No match: “${typed}” will be used as a custom model ID.`,
  modelGroupError: (error: string) => `Could not list models: ${error}`,
  fallbackLabel: "Fallback models",
  fallbackHint:
    "Tried in order on this gateway when the model above is refused (403/404/429/unknown model). Then the next gateway.",
  fallbackAddInputLabel: "Fallback model to add",
  fallbackAddLabel: "Add",
  fallbackListLabel: "Fallback models in the order tried",
  fallbackEmpty: "No fallback models",
  fallbackMoveUpLabel: (modelId: string) => `Move ${modelId} up`,
  fallbackMoveDownLabel: (modelId: string) => `Move ${modelId} down`,
  fallbackRemoveLabel: "Remove",
  fallbackRemoveAriaLabel: (modelId: string) => `Remove ${modelId}`,
  mappingLabel: "Model mappings",
  mappingHint:
    "When Claude Code asks for a model whose name contains this text, use another model on this gateway. Example: haiku. The first match wins; anything else uses the model above.",
  mappingMatchLabel: "Requested model contains",
  mappingMatchPlaceholder: "haiku",
  mappingModelLabel: "Use model",
  mappingAddLabel: "Add",
  mappingAddAriaLabel: "Add mapping",
  mappingListLabel: "Model mappings in the order checked",
  mappingEmpty: "No mappings",
  mappingText: (match: string, modelId: string) => `${match} → ${modelId}`,
  mappingMoveUpLabel: (match: string) => `Move mapping ${match} up`,
  mappingMoveDownLabel: (match: string) => `Move mapping ${match} down`,
  mappingRemoveLabel: "Remove",
  mappingRemoveAriaLabel: (match: string) => `Remove mapping ${match}`,
  effortLabel: "Effort level",
  ultraModeLabel: "Ultra mode",
  enabledLabel: "Enabled",
  /** Create form, the selected type is off on the server. */
  enabledTypeOffCreateNote: (type: string) =>
    `${type} is disabled in the server configuration. The gateway is created switched off.`,
  /** Edit form, a stored-off gateway of a type that is off on the server. */
  enabledTypeOffLockedNote: (type: string) =>
    `${type} is disabled in the server configuration. This gateway cannot be switched on until the server enables the type.`,
  /** Edit form, a stored-on gateway of a type that is off on the server. */
  enabledTypeOffOnNote: (type: string) =>
    `${type} is disabled in the server configuration. This gateway is not used even when enabled, and once saved off it cannot be switched on again.`,
  ultraModeDisabledHint:
    "The selected model does not support ultra mode.",
  credentialsLabel: "Credentials",
  credentialsEditNote:
    "Stored secrets are never shown. Leave a field empty to keep its saved value.",
  credentialOptionalTag: "optional",
  credentialSavedBadge: "saved",
  credentialSavedPlaceholder: "Saved — leave empty to keep",
  credentialShowLabel: "Show",
  credentialHideLabel: "Hide",
  credentialRemoveLabel: "Remove",
  credentialUndoLabel: "Undo",
  credentialWillBeRemoved: "Will be removed on save",
  credentialMaskedValue: "••••••",
  modelNeedsCredentialsHint: (keys: readonly string[]) =>
    `Fill in ${joinKeys(keys)} to load the model list.`,
  modelLoadFailedHint: (detail: string) => `Could not load models: ${detail}`,
  example: (value: string) => `e.g. ${value}`,
  credentialsUnexpectedKeysWarning: (keys: readonly string[], providerType: string) =>
    `${providerType} does not use ${keys.join(", ")}. ${keys.length === 1 ? "It" : "They"} will still be saved.`,
  credentialsAddLabel: "Add credential",
  credentialsRemoveLabel: "Remove",
  credentialsKeyPlaceholder: "Key (e.g. apiKey)",
  credentialsValuePlaceholder: "Value",
  credentialsValueAriaLabel: "Credential value",
  credentialsKeyAriaLabel: "Credential key",
  saveLabel: "Save gateway",
  createLabel: "Create gateway",
  cancelLabel: "Cancel",
  savingLabel: "Saving…",
  networkError: "Could not reach the server. Check your connection and try again.",
  credentialRowIncomplete: "Enter both a key and a value, or clear the row.",
  credentialKeyDuplicate: "Each key can be used once. Rename or remove the repeated row.",
  loadingConfig: "Loading gateway",
  discardTitle: "Discard changes?",
  discardDescription: (gatewayName: string | undefined) =>
    `You have unsaved changes to ${gatewayName ?? "this gateway"}.`,
  discardKeepEditingLabel: "Keep editing",
  discardConfirmLabel: "Discard",
  validation: {
    nameRequired: "Name is required.",
    modelRequired: "Model is required.",
    priorityInteger: "Priority must be a whole number of 1 or greater.",
    effortInvalid: "Choose an effort level.",
    providerInvalid: "Choose a provider type.",
    credentialKeyRequired:
      "A credential row needs a key or an empty row to remove.",
    credentialRequired: (key: string) => `Enter ${key}.`,
    fallback: {
      tooMany: (max: number) => `Up to ${max} fallback models. Remove one before adding another.`,
      blank: "A fallback model cannot be blank.",
      tooLong: (max: number) => `A fallback model ID can be at most ${max} characters.`,
      samePrimary: (modelId: string) => `${modelId} is already the primary model. Pick a different fallback.`,
      duplicate: (modelId: string) => `${modelId} is already in the fallback list.`,
    },
    mapping: {
      tooMany: (max: number) => `Up to ${max} model mappings. Remove one before adding another.`,
      matchBlank: "The requested model text cannot be blank.",
      matchTooLong: (max: number) => `The requested model text can be at most ${max} characters.`,
      duplicate: (match: string) => `${match} is already mapped.`,
      modelBlank: "The model to use cannot be blank.",
      modelTooLong: (max: number) => `The model to use can be at most ${max} characters.`,
      pending: "Add this mapping or clear it first",
    },
  },
} as const;
