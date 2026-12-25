import { useCallback, useMemo, useState } from "react";

import type { CreateGatewayConfigurationRequest, Credentials, EffortLevel, GatewayConfiguration, ModelMapping, ProviderType, UpdateGatewayConfigurationRequest } from "../api/types";
import { typedSchemaCredentials } from "../features/gateway-form/credentialSchema";
import { makeInitialValues, prefilledCredentials, validateGatewayForm, type GatewayFormField, type GatewayFormErrors, type GatewayFormValidationOptions, type GatewayFormValues } from "../features/gateway-form/validation";

function trimmedModels(models: readonly string[]): string[] {
  return models.map((model) => model.trim());
}

function sameList(a: readonly string[], b: readonly string[]): boolean {
  return a.length === b.length && a.every((item, index) => item === b[index]);
}

function trimmedMappings(mappings: readonly ModelMapping[]): ModelMapping[] {
  return mappings.map(({ match, modelId }) => ({ match: match.trim(), modelId: modelId.trim() }));
}

function sameMappings(a: readonly ModelMapping[], b: readonly ModelMapping[]): boolean {
  return (
    a.length === b.length &&
    a.every((mapping, index) => mapping.match === b[index].match && mapping.modelId === b[index].modelId)
  );
}

function trimCredentials(credentials: Credentials): Credentials {
  const result: Credentials = {};
  for (const [key, value] of Object.entries(credentials)) {
    if (key.trim() !== "" || value !== "") result[key] = value;
  }
  return result;
}

/**
 * Shared form state and behavior for gateway create (createRequest)
 * and edit (updateRequest diff vs the loaded config).
 */
export function useGatewayForm(initial?: GatewayFormValues, options: GatewayFormValidationOptions = {}) {
  const { providerLocked = false } = options;
  const [values, setValues] = useState<GatewayFormValues>(initial ?? makeInitialValues());
  const [errors, setErrors] = useState<GatewayFormErrors>({});

  const setField = useCallback(<K extends keyof GatewayFormValues>(field: K, value: GatewayFormValues[K]) => {
    setValues((current) => ({ ...current, [field]: value }));
    setErrors((current) => {
      if (!(field in current)) return current;
      const next = { ...current };
      delete next[field as GatewayFormField];
      return next;
    });
  }, []);

  const validate = useCallback((): GatewayFormErrors => {
    const found = validateGatewayForm(values, { providerLocked });
    setErrors(found);
    return found;
  }, [values, providerLocked]);

  /** `schemaKeys`: the credential keys of the current provider type's schema. */
  const createRequest = useCallback((schemaKeys: readonly string[] = []): CreateGatewayConfigurationRequest => {
    const fallbackModelIds = trimmedModels(values.fallbackModelIds);
    const modelMappings = trimmedMappings(values.modelMappings);
    return {
      name: values.name.trim(),
      // validate() rejects anything but a ProviderType before a create request.
      providerType: values.providerType as ProviderType,
      priority: Number(values.priority),
      modelId: values.modelId.trim(),
      ...(fallbackModelIds.length > 0 ? { fallbackModelIds } : {}),
      ...(modelMappings.length > 0 ? { modelMappings } : {}),
      effortLevel: values.effortLevel,
      ultraMode: values.ultraMode,
      enabled: values.enabled,
      credentials: {
        ...typedSchemaCredentials(schemaKeys, values.schemaCredentials),
        ...trimCredentials(values.credentials),
      },
    };
  }, [values]);

  const updateRequest = useCallback(
    (config: GatewayConfiguration, schemaKeys: readonly string[] = []): UpdateGatewayConfigurationRequest => {
      const req: UpdateGatewayConfigurationRequest = {};
      if (values.name.trim() !== config.name) req.name = values.name.trim();
      if (Number(values.priority) !== config.priority) req.priority = Number(values.priority);
      if (values.modelId.trim() !== config.modelId) req.modelId = values.modelId.trim();
      const fallbackModelIds = trimmedModels(values.fallbackModelIds);
      if (!sameList(fallbackModelIds, config.fallbackModelIds ?? [])) req.fallbackModelIds = fallbackModelIds;
      const modelMappings = trimmedMappings(values.modelMappings);
      if (!sameMappings(modelMappings, config.modelMappings ?? [])) req.modelMappings = modelMappings;
      if (values.effortLevel !== config.effortLevel) req.effortLevel = values.effortLevel as EffortLevel;
      if (values.ultraMode !== config.ultraMode) req.ultraMode = values.ultraMode;
      if (values.enabled !== config.enabled) req.enabled = values.enabled;
      // Updates are per key: send only values typed now (blank keeps the
      // stored value) and the keys marked for removal.
      const credentials = {
        ...typedSchemaCredentials(
          schemaKeys,
          values.schemaCredentials,
          prefilledCredentials(config),
          values.removeCredentialKeys,
        ),
        ...trimCredentials(values.credentials),
      };
      if (Object.keys(credentials).length > 0) req.credentials = credentials;
      if (values.removeCredentialKeys.length > 0) req.removeCredentialKeys = [...values.removeCredentialKeys];
      return req;
    },
    [values],
  );

  return useMemo(
    () => ({ values, errors, setField, validate, createRequest, updateRequest }),
    [values, errors, setField, validate, createRequest, updateRequest],
  );
}
