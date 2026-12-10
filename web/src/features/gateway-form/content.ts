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
  modelManualHint: (example: string | undefined) =>
    example === undefined
      ? "No model list available — enter the model ID manually."
      : `No model list available — enter the model ID manually (e.g. ${example}).`,
  /** Manual-entry model example per provider type; unknown types get none. */
  modelExamples: {
    "anthropic-subscription": "claude-fable-5-2",
    "anthropic-api-key": "claude-opus-5-5",
    "api-key": "gpt-4o-mini",
  } as Readonly<Record<string, string>>,
  modelManualLabel: "Model ID (manual entry)",
  effortLabel: "Effort level",
  ultraModeLabel: "Ultra mode",
  enabledLabel: "Enabled",
  ultraModeDisabledHint:
    "The selected model does not support ultra mode.",
  credentialsLabel: "Credentials",
  credentialsEmptyNote:
    "Stored credentials are never displayed. Saving replaces all stored credentials with the rows entered here — leave every row empty to keep the stored credentials.",
  /** Credential keys each provider type reads; unknown types get no hint. */
  credentialKeys: {
    "anthropic-subscription": ["oauthAccessToken"],
    "anthropic-api-key": ["apiKey", "baseUrl"],
    "api-key": ["baseUrl", "apiKey"],
  } as Readonly<Record<string, readonly string[]>>,
  credentialsExpectedKeysHint: (keys: readonly string[]) =>
    `Expected keys: ${keys.join(", ")}.`,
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
  },
} as const;
