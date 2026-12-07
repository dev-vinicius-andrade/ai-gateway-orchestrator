import { useCallback, useMemo, useState } from "react";

import type { CreateGatewayConfigurationRequest, Credentials, EffortLevel, GatewayConfiguration, UpdateGatewayConfigurationRequest } from "../api/types";
import { makeInitialValues, validateGatewayForm, type GatewayFormField, type GatewayFormErrors, type GatewayFormValues } from "../features/gateway-form/validation";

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
export function useGatewayForm(initial?: GatewayFormValues) {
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
    const found = validateGatewayForm(values);
    setErrors(found);
    return found;
  }, [values]);

  const createRequest = useCallback((): CreateGatewayConfigurationRequest => {
    return {
      name: values.name.trim(),
      providerType: values.providerType,
      priority: Number(values.priority),
      modelId: values.modelId.trim(),
      effortLevel: values.effortLevel,
      ultraMode: values.ultraMode,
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
