import { useCallback, useState } from "react";

import { ApiError, apiClient } from "../../api/client";
import type { GatewayConfiguration } from "../../api/types";
import { content } from "../../content";

export interface EnabledSwitchClient {
  setGatewayEnabled(id: string, enabled: boolean): Promise<GatewayConfiguration>;
}

export interface EnabledSwitchView {
  /** The requested value while pending, else the stored one. */
  checked: boolean;
  pending: boolean;
  error: string | null;
}

function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.problem.detail ?? error.message;
  return content.errorNetworkMessage;
}

function withEntry<V>(map: ReadonlyMap<string, V>, id: string, value: V): ReadonlyMap<string, V> {
  return new Map(map).set(id, value);
}

function withoutEntry<V>(map: ReadonlyMap<string, V>, id: string): ReadonlyMap<string, V> {
  if (!map.has(id)) return map;
  const next = new Map(map);
  next.delete(id);
  return next;
}

/**
 * Enable switches of the gateway rows, each independent: a switch shows the
 * requested value while its PATCH is pending, hands the server copy to
 * onSaved, and reverts with an error message when the request fails.
 */
export function useEnabledSwitches(
  onSaved: (updated: GatewayConfiguration) => void,
  client: EnabledSwitchClient = apiClient,
) {
  const [requested, setRequested] = useState<ReadonlyMap<string, boolean>>(() => new Map());
  const [errors, setErrors] = useState<ReadonlyMap<string, string>>(() => new Map());

  const view = useCallback(
    (gateway: GatewayConfiguration): EnabledSwitchView => {
      const pendingValue = requested.get(gateway.id);
      return {
        checked: pendingValue ?? gateway.enabled,
        pending: pendingValue !== undefined,
        error: errors.get(gateway.id) ?? null,
      };
    },
    [errors, requested],
  );

  const toggle = useCallback(
    async (gateway: GatewayConfiguration, enabled: boolean) => {
      if (requested.has(gateway.id)) return;
      setRequested((current) => withEntry(current, gateway.id, enabled));
      setErrors((current) => withoutEntry(current, gateway.id));
      try {
        onSaved(await client.setGatewayEnabled(gateway.id, enabled));
      } catch (failure) {
        setErrors((current) => withEntry(current, gateway.id, errorMessage(failure)));
      } finally {
        setRequested((current) => withoutEntry(current, gateway.id));
      }
    },
    [client, onSaved, requested],
  );

  return { view, toggle };
}
