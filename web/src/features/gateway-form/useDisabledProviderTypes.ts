import { useEffect, useState } from "react";

import type { ProviderTypeInfo } from "../../api/types";

const NONE: ReadonlySet<string> = new Set();

/**
 * Provider types the server configuration turns off. Empty while loading,
 * when the request fails, or when no loader is given: the form then shows
 * plain type names.
 */
export function useDisabledProviderTypes(
  fetchProviderTypes: (() => Promise<ProviderTypeInfo[]>) | undefined,
): ReadonlySet<string> {
  const [disabled, setDisabled] = useState<ReadonlySet<string>>(NONE);

  useEffect(() => {
    if (fetchProviderTypes === undefined) return;
    let cancelled = false;
    // Deferred so a synchronous loader failure also lands in the catch.
    Promise.resolve()
      .then(fetchProviderTypes)
      .then((types) => {
        if (cancelled) return;
        setDisabled(new Set(types.filter((type) => !type.enabled).map((type) => type.providerType)));
      })
      .catch(() => {
        if (!cancelled) setDisabled(NONE);
      });
    return () => {
      cancelled = true;
    };
  }, [fetchProviderTypes]);

  return disabled;
}
