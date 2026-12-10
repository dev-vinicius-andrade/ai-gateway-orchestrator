import type { CredentialField, Credentials } from "../../api/types";

/**
 * Built-in credential schema, used only while GET /api/provider-types has not
 * answered, when it fails, or when an older backend omits the schema. The
 * server's schema is the source of truth.
 */
export const FALLBACK_CREDENTIAL_FIELDS: Readonly<Record<string, readonly CredentialField[]>> = {
  "anthropic-subscription": [
    {
      key: "oauthAccessToken",
      required: true,
      secret: true,
      example: "sk-ant-oat01-...",
      description: "Token printed by `claude setup-token`.",
    },
  ],
  "anthropic-api-key": [
    {
      key: "apiKey",
      required: true,
      secret: true,
      example: "sk-ant-api03-...",
      description: "Anthropic API key, or the key of an Anthropic-compatible service.",
    },
    {
      key: "baseUrl",
      required: false,
      secret: false,
      example: "https://api.anthropic.com",
      description: "Only for an Anthropic-compatible service; leave empty for Anthropic.",
    },
  ],
  "api-key": [
    {
      key: "baseUrl",
      required: true,
      secret: false,
      example: "https://api.openai.com",
      description: "Base URL of the OpenAI-compatible service, without /v1.",
    },
    {
      key: "apiKey",
      required: true,
      secret: true,
      example: "sk-...",
      description: "API key of that service.",
    },
  ],
};

/** Lists models without credentials: the server returns its built-in list. */
export const BUILT_IN_MODELS_PROVIDER_TYPE = "anthropic-subscription";

function isFilled(value: string | undefined): value is string {
  return value !== undefined && value.trim() !== "";
}

/**
 * Credential values the user typed for the schema keys: non-blank, not marked
 * for removal, and not merely the prefilled stored value (edit form).
 */
export function typedSchemaCredentials(
  fieldKeys: readonly string[],
  values: Credentials,
  prefilled: Credentials = {},
  removed: readonly string[] = [],
): Credentials {
  const result: Credentials = {};
  for (const key of fieldKeys) {
    const value = values[key];
    if (!isFilled(value) || removed.includes(key) || prefilled[key] === value) continue;
    result[key] = value;
  }
  return result;
}

/** Required schema keys that are neither typed nor already stored. */
export function missingRequiredKeys(
  fields: readonly CredentialField[],
  typed: Credentials,
  storedKeys: readonly string[] = [],
): string[] {
  return fields
    .filter((field) => field.required && !isFilled(typed[field.key]) && !storedKeys.includes(field.key))
    .map((field) => field.key);
}
