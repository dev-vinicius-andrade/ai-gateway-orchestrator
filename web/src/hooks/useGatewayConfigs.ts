import { useCallback, useEffect, useState } from "react";

import { ApiError, apiClient } from "../api/client";
import type { GatewayConfiguration } from "../api/types";
import { useAsync } from "./useAsync";

/** The subset of the API client the gateway list needs; injectable for tests. */
export interface GatewayConfigClient {
  listGatewayConfigurations(): Promise<GatewayConfiguration[]>;
  updateGatewayConfiguration(
    id: string,
    req: { priority?: number },
  ): Promise<GatewayConfiguration>;
  deleteGatewayConfiguration(id: string): Promise<void>;
}

export type MoveDirection = "up" | "down";

/**
 * Deterministic display order: priority asc, then updatedAt asc,
 * then id as a final stable tie-breaker.
 */
export function sortGatewayConfigurations(
  configs: readonly GatewayConfiguration[],
): GatewayConfiguration[] {
  return [...configs].sort(
    (a, b) =>
      a.priority - b.priority ||
      a.updatedAt.localeCompare(b.updatedAt) ||
      a.id.localeCompare(b.id),
  );
}

function messageOf(error: unknown): string {
  return error instanceof Error && error.message ? error.message : "Unknown error";
}

export function useGatewayConfigs(client: GatewayConfigClient = apiClient) {
  const { state, reload } = useAsync(() => client.listGatewayConfigurations());
  const [items, setItems] = useState<GatewayConfiguration[] | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [missingGatewayNotice, setMissingGatewayNotice] = useState(false);

  useEffect(() => {
    if (state.status === "ready") setItems(sortGatewayConfigurations(state.data));
  }, [state]);

  const move = useCallback(
    async (id: string, direction: MoveDirection) => {
      if (items === null || busyId !== null) return;

      const from = items.findIndex((config) => config.id === id);
      const to = direction === "up" ? from - 1 : from + 1;
      if (from === -1 || to < 0 || to >= items.length) return;

      const next = [...items];
      [next[from], next[to]] = [next[to], next[from]];
      const renumbered = next.map((config, index) => ({
        ...config,
        priority: index + 1,
      }));

      setItems(renumbered);
      setBusyId(id);
      setActionError(null);
      try {
        for (const after of renumbered) {
          const before = items.find((config) => config.id === after.id);
          if (before && before.priority !== after.priority) {
            await client.updateGatewayConfiguration(after.id, {
              priority: after.priority,
            });
          }
        }
      } catch (error) {
        setActionError(messageOf(error));
        reload();
      } finally {
        setBusyId(null);
      }
    },
    [busyId, client, items, reload],
  );

  const remove = useCallback(
    async (id: string) => {
      if (busyId !== null) return;

      setBusyId(id);
      setActionError(null);
      setMissingGatewayNotice(false);
      try {
        await client.deleteGatewayConfiguration(id);
        setItems(
          (current) =>
            current?.filter((config) => config.id !== id) ?? null,
        );
        reload();
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) {
          setMissingGatewayNotice(true);
          reload();
        } else {
          setActionError(messageOf(error));
        }
      } finally {
        setBusyId(null);
      }
    },
    [busyId, client, reload],
  );

  return {
    items,
    isLoading: items === null && state.status !== "error",
    loadError: state.status === "error" ? state.error : null,
    busy: busyId !== null,
    actionError,
    missingGatewayNotice,
    reload,
    move,
    remove,
  };
}
