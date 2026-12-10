import { useCallback, useEffect, useMemo, useState } from "react";

import type { CredentialField, ProviderTypeInfo } from "../../api/types";
import { FALLBACK_CREDENTIAL_FIELDS } from "./credentialSchema";

const NO_FIELDS: readonly CredentialField[] = [];

export interface ProviderTypes {
  /** Provider types the server configuration turns off. */
  disabled: ReadonlySet<string>;
  /** Credential fields of a type, in display order. */
  credentialFields(providerType: string): readonly CredentialField[];
}

/**
 * Loads the provider types with their credential schema in one request.
 * While loading, when the request fails, when no loader is given, or for a
 * type the server sends without a schema, the built-in fallback applies and
 * no type is marked disabled.
 */
export function useProviderTypes(
  fetchProviderTypes: (() => Promise<ProviderTypeInfo[]>) | undefined,
): ProviderTypes {
  const [types, setTypes] = useState<readonly ProviderTypeInfo[]>([]);

  useEffect(() => {
    if (fetchProviderTypes === undefined) return;
    let cancelled = false;
    // Deferred so a synchronous loader failure also lands in the catch.
    Promise.resolve()
      .then(fetchProviderTypes)
      .then((loaded) => {
        if (!cancelled) setTypes(loaded);
      })
      .catch(() => {
        if (!cancelled) setTypes([]);
      });
    return () => {
      cancelled = true;
    };
  }, [fetchProviderTypes]);

  const disabled = useMemo<ReadonlySet<string>>(
    () => new Set(types.filter((type) => !type.enabled).map((type) => type.providerType)),
    [types],
  );

  const credentialFields = useCallback(
    (providerType: string): readonly CredentialField[] => {
      const fromServer = types.find((type) => type.providerType === providerType)?.credentials;
      return fromServer ?? FALLBACK_CREDENTIAL_FIELDS[providerType] ?? NO_FIELDS;
    },
    [types],
  );

  return { disabled, credentialFields };
}
