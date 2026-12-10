import { useCallback, useMemo, useState } from "react";

import type { CreateGatewayConfigurationRequest, Credentials, EffortLevel, GatewayConfiguration, ProviderType, UpdateGatewayConfigurationRequest } from "../api/types";
import { makeInitialValues, validateGatewayForm, type GatewayFormField, type GatewayFormErrors, type GatewayFormValidationOptions, type GatewayFormValues } from "../features/gateway-form/validation";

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

  const createRequest = useCallback((): CreateGatewayConfigurationRequest => {
    return {
      name: values.name.trim(),
      // validate() rejects anything but a ProviderType before a create request.
      providerType: values.providerType as ProviderType,
      priority: Number(values.priority),
      modelId: values.modelId.trim(),
      effortLevel: values.effortLevel,
      ultraMode: values.ultraMode,
      enabled: values.enabled,
      credentials: trimCredentials(values.credentials),
    };
  }, [values]);

  const updateRequest = useCallback(
    (config: GatewayConfiguration): UpdateGatewayConfigurationRequest => {
      const req: UpdateGatewayConfigurationRequest = {};
      if (values.name.trim() !== config.name) req.name = values.name.trim();
      if (Number(values.priority) !== config.priority) req.priority = Number(values.priority);
      if (values.modelId.trim() !== config.modelId) req.modelId = values.modelId.trim();
      if (values.effortLevel !== config.effortLevel) req.effortLevel = values.effortLevel as EffortLevel;
      if (values.ultraMode !== config.ultraMode) req.ultraMode = values.ultraMode;
      if (values.enabled !== config.enabled) req.enabled = values.enabled;
      const credentials = trimCredentials(values.credentials);
      // Credentials are write-only: include only when new values were entered,
      // otherwise the backend would wipe the stored ones.
      if (Object.keys(credentials).length > 0) req.credentials = credentials;
      return req;
    },
    [values],
  );

  return useMemo(
    () => ({ values, errors, setField, validate, createRequest, updateRequest }),
    [values, errors, setField, validate, createRequest, updateRequest],
  );
}
