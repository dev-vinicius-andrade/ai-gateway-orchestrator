import { useMemo } from "react";

import { apiClient } from "../../api/client";
import type { RoutingHistoryEntry } from "../../api/types";
import { useAsync } from "../../hooks/useAsync";

export const HISTORY_LIMIT = 50;

/** clean = first try served it; failover = served after a failed attempt. */
export type RoutingResult = "clean" | "failover" | "failed";

export function classifyEntry(entry: RoutingHistoryEntry): RoutingResult {
  if (entry.outcome === "failed") return "failed";
  return entry.attempts.some((attempt) => !attempt.succeeded) ? "failover" : "clean";
}

export function isExpandable(entry: RoutingHistoryEntry): boolean {
  return entry.outcome === "failed" || entry.attempts.length > 1;
}

/**
 * Fallback client sort: newest first, id breaks ties, so the order is
 * deterministic even if the backend list arrives unordered.
 */
export function orderNewestFirst(entries: RoutingHistoryEntry[]): RoutingHistoryEntry[] {
  return [...entries].sort(
    (a, b) =>
      Date.parse(b.occurredAt) - Date.parse(a.occurredAt) || a.id.localeCompare(b.id),
  );
}

export function orderAttempts(entry: RoutingHistoryEntry) {
  return [...entry.attempts].sort((a, b) => a.order - b.order);
}

export function useRoutingHistory() {
  const { state, reload } = useAsync(() => apiClient.listRoutingHistory(HISTORY_LIMIT));

  const entries = useMemo(
    () => (state.status === "ready" ? orderNewestFirst(state.data) : []),
    [state],
  );

  return { state, entries, reload };
}
