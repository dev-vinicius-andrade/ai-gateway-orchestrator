import { useCallback, useState } from "react";

import { ApiError, apiClient } from "../../api/client";
import type { ApiKey, CreatedApiKey, SetupStatus } from "../../api/types";
import { content } from "../../content";
import { useAsync, type AsyncState } from "../../hooks/useAsync";

export interface ApiKeysClient {
  listApiKeys(): Promise<ApiKey[]>;
  createApiKey(name: string): Promise<CreatedApiKey>;
  revokeApiKey(id: string): Promise<void>;
  getSetupStatus(): Promise<SetupStatus>;
}

export interface ApiKeysModel {
  keys: AsyncState<ApiKey[]>;
  reload(): void;
  legacyApiKeyConfigured: boolean;
  /** Creates a key and refreshes the list; the returned secret is never stored here. */
  create(name: string): Promise<CreatedApiKey>;
  /** Revokes and refreshes the list; rejects with the failure. */
  revoke(id: string): Promise<void>;
}

function errorOf(error: unknown): Error {
  return error instanceof Error ? error : new Error(String(error));
}

/** The key list, the legacy-key flag, and create / revoke. */
export function useApiKeys(client: ApiKeysClient = apiClient): ApiKeysModel {
  const { state: keys, reload } = useAsync(() => client.listApiKeys());
  // The warning is a nicety: a failed status check simply hides it.
  const { state: status } = useAsync(() => client.getSetupStatus().catch(() => null));
  const legacyApiKeyConfigured = status.status === "ready" && status.data?.legacyApiKeyConfigured === true;

  const create = useCallback(
    async (name: string) => {
      const created = await client.createApiKey(name);
      reload();
      return created;
    },
    [client, reload],
  );

  const revoke = useCallback(
    async (id: string) => {
      try {
        await client.revokeApiKey(id);
      } catch (error) {
        // Already gone: the list is stale, refresh it rather than fail.
        if (!(error instanceof ApiError && error.status === 404)) throw errorOf(error);
      }
      reload();
    },
    [client, reload],
  );

  return { keys, reload, legacyApiKeyConfigured, create, revoke };
}

/** Holds the confirm-dialog target and the revoke request's progress. */
export function useRevokeFlow(revoke: (id: string) => Promise<void>) {
  const [target, setTarget] = useState<ApiKey | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  function request(key: ApiKey) {
    setError(null);
    setNotice(null);
    setTarget(key);
  }

  async function confirm(): Promise<void> {
    if (target === null) return;
    setBusy(true);
    try {
      await revoke(target.id);
      setNotice(target.name);
    } catch (failure) {
      setError(failure instanceof ApiError ? failure.message : content.errorNetworkMessage);
    } finally {
      setBusy(false);
      setTarget(null);
    }
  }

  return { target, busy, error, notice, request, confirm, cancel: () => setTarget(null) };
}
