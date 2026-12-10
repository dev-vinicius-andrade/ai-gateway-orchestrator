import { useCallback, useEffect, useRef, useState } from "react";

import { ApiError, apiClient } from "../api/client";
import { gatewayListCopy } from "../features/gateway-list/copy";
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

/** The reorder op that failed mid-fan-out; drives the retry affordance. */
export interface ReorderFailure {
  id: string;
  kind: "move" | "top";
  direction: MoveDirection;
}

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
  const [reorderFailure, setReorderFailure] = useState<ReorderFailure | null>(null);
  const [missingGatewayNotice, setMissingGatewayNotice] = useState(false);
  const lastMoveRef = useRef<ReorderFailure | null>(null);

  useEffect(() => {
    if (state.status === "ready") setItems(sortGatewayConfigurations(state.data));
  }, [state]);

  const applyReorder = useCallback(
    async (next: GatewayConfiguration[], op: ReorderFailure) => {
      const renumbered = next.map((config, index) => ({
        ...config,
        priority: index + 1,
      }));

      setItems(renumbered);
      setBusyId(op.id);
      setActionError(null);
      setReorderFailure(null);
      try {
        for (const after of renumbered) {
          const before = items?.find((config) => config.id === after.id);
          if (before && before.priority !== after.priority) {
            await client.updateGatewayConfiguration(after.id, {
              priority: after.priority,
            });
          }
        }
      } catch (error) {
        // Some PUTs may already have applied server-side; the refetch
        // resyncs the UI and the page explains the partial application.
        setActionError(`${gatewayListCopy.reorderFailed} (${messageOf(error)})`);
        setReorderFailure(op);
        reload();
      } finally {
        setBusyId(null);
      }
    },
    [client, items, reload],
  );

  const move = useCallback(
    async (id: string, direction: MoveDirection) => {
      if (items === null || busyId !== null) return;

      const from = items.findIndex((config) => config.id === id);
      const to = direction === "up" ? from - 1 : from + 1;
      if (from === -1 || to < 0 || to >= items.length) return;

      const next = [...items];
      [next[from], next[to]] = [next[to], next[from]];
      const op: ReorderFailure = { id, kind: "move", direction };
      lastMoveRef.current = op;
      await applyReorder(next, op);
    },
    [applyReorder, busyId, items],
  );

  const moveTop = useCallback(
    async (id: string) => {
      if (items === null || busyId !== null) return;

      const from = items.findIndex((config) => config.id === id);
      if (from <= 0) return;

      const moved = items[from];
      const op: ReorderFailure = { id, kind: "top", direction: "up" };
      lastMoveRef.current = op;
      await applyReorder(
        [moved, ...items.filter((config) => config.id !== id)],
        op,
      );
    },
    [applyReorder, busyId, items],
  );

  const retryLastMove = useCallback(async () => {
    const last = lastMoveRef.current;
    if (last === null || busyId !== null) return;
    if (last.kind === "top") await moveTop(last.id);
    else await move(last.id, last.direction);
  }, [busyId, move, moveTop]);

  /** Resolves true only when the gateway was deleted by this call. */
  const remove = useCallback(
    async (id: string): Promise<boolean> => {
      if (busyId !== null) return false;

      setBusyId(id);
      setActionError(null);
      setReorderFailure(null);
      setMissingGatewayNotice(false);
      try {
        await client.deleteGatewayConfiguration(id);
        setItems(
          (current) =>
            current?.filter((config) => config.id !== id) ?? null,
        );
        reload();
        return true;
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) {
          setMissingGatewayNotice(true);
          reload();
        } else {
          setActionError(messageOf(error));
        }
        return false;
      } finally {
        setBusyId(null);
      }
    },
    [busyId, client, reload],
  );

  /**
   * Applies a server copy of one gateway (e.g. after switching it on or off).
   * The local priority wins: a reorder may still be settling server-side.
   */
  const replaceItem = useCallback((updated: GatewayConfiguration) => {
    setItems(
      (current) =>
        current?.map((config) =>
          config.id === updated.id ? { ...updated, priority: config.priority } : config,
        ) ?? null,
    );
  }, []);

  return {
    items,
    isLoading: items === null && state.status !== "error",
    loadError: state.status === "error" ? state.error : null,
    busy: busyId !== null,
    busyId,
    actionError,
    reorderFailure,
    missingGatewayNotice,
    reload,
    move,
    moveTop,
    retryLastMove,
    remove,
    replaceItem,
  };
}
