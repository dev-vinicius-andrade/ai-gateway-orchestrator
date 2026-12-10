import { useEffect, useMemo, useState } from "react";

import { apiClient } from "../../api/client";
import type {
  GatewayConfiguration,
  RoutingStatus,
} from "../../api/types";
import { useAsync } from "../../hooks/useAsync";
import { isGatewayActive } from "../gateway-list/activity";

export type DashboardStatusState =
  | { status: "loading" }
  | { status: "ready"; value: RoutingStatus; detail: string | null };

/** Status shown while a probe is loading or after its fetch failed. */
export const FALLBACK_STATUS: RoutingStatus = "unknown";

export interface DashboardSummary {
  totalGateways: number;
  /** Enabled gateways whose provider type the server also enables. */
  activeGateways: number;
  /** The highest-priority active gateway; undefined when none is active. */
  highestPriority: GatewayConfiguration | undefined;
  ultraEnabledCount: number;
}

export function summarize(configs: GatewayConfiguration[]): DashboardSummary {
  const ordered = orderByPriority(configs);
  const active = ordered.filter(isGatewayActive);

  return {
    totalGateways: ordered.length,
    activeGateways: active.length,
    highestPriority: active[0],
    ultraEnabledCount: ordered.filter((c) => c.ultraMode).length,
  };
}

/**
 * Fallback client sort: priority ascending; updatedAt then id break ties so
 * the order is fully deterministic even if the backend list is unordered.
 */
export function orderByPriority(
  configs: GatewayConfiguration[],
): GatewayConfiguration[] {
  return [...configs].sort(
    (a, b) =>
      a.priority - b.priority ||
      a.updatedAt.localeCompare(b.updatedAt) ||
      a.id.localeCompare(b.id),
  );
}

/**
 * Fetches the live routing status for one gateway. While the probe is in
 * flight, or if its request fails, the neutral fallback is shown.
 */
export function useRoutingStatus(id: string): DashboardStatusState {
  const [state, setState] = useState<DashboardStatusState>({
    status: "loading",
  });

  useEffect(() => {
    let cancelled = false;
    setState({ status: "loading" });
    // Deferred so a synchronous client failure becomes a rejection the
    // catch below can turn into the neutral fallback.
    Promise.resolve()
      .then(() => apiClient.getGatewayRoutingStatus(id))
      .then((result) => {
        if (!cancelled)
          setState({
            status: "ready",
            value: result.status,
            detail: result.detail ?? null,
          });
      })
      .catch(() => {
        if (!cancelled)
          setState({ status: "ready", value: FALLBACK_STATUS, detail: null });
      });
    return () => {
      cancelled = true;
    };
  }, [id]);

  return state;
}

export function useDashboard() {
  const { state, reload } = useAsync(() => apiClient.listGatewayConfigurations());

  const summary = useMemo(
    () => (state.status === "ready" ? summarize(state.data) : undefined),
    [state],
  );

  const orderedConfigs = useMemo(
    () => (state.status === "ready" ? orderByPriority(state.data) : []),
    [state],
  );

  return { state, summary, orderedConfigs, reload };
}
