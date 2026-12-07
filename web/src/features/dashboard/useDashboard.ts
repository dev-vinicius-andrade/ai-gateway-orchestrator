import { useMemo } from "react";

import { apiClient } from "../../api/client";
import type {
  GatewayConfiguration,
  GatewayRoutingStatus,
} from "../../api/types";
import { useAsync } from "../../hooks/useAsync";

/**
 * Derives routing status from configuration data.
 *
 * No live status endpoint exists yet: a gateway whose configuration is
 * present in the backend is considered "configured". The "unknown" and
 * "unreachable" branches are kept for the future endpoint contract but
 * cannot occur while status is derived this way.
 */
export function deriveRoutingStatus(
  config: GatewayConfiguration,
): GatewayRoutingStatus {
  void config;
  return "configured";
}

export interface DashboardSummary {
  totalGateways: number;
  highestPriority: GatewayConfiguration | undefined;
  ultraEnabledCount: number;
}

export function summarize(
  configs: GatewayConfiguration[],
): DashboardSummary {
  const ordered = orderByPriority(configs);

  return {
    totalGateways: ordered.length,
    highestPriority: ordered[0],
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
