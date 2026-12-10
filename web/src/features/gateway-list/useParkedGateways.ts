import { useEffect, useState } from "react";

import { apiClient } from "../../api/client";
import type { RelayEvent } from "../../api/types";

const RECENT_WINDOW = 200;

/** Gateway ids whose latest recorded event is `gateway-parked`. */
export function parkedGatewayIds(events: readonly RelayEvent[]): Set<string> {
  const latest = new Map<string, RelayEvent>();
  for (const event of events) {
    if (event.gatewayId === null) continue;
    const known = latest.get(event.gatewayId);
    if (known === undefined || event.occurredAt >= known.occurredAt) latest.set(event.gatewayId, event);
  }
  const parked = [...latest.entries()].filter(([, event]) => event.kind === "gateway-parked");
  return new Set(parked.map(([gatewayId]) => gatewayId));
}

/**
 * Which gateways the breaker switched off, from the last 200 events across
 * sessions; read once per visit. Best effort: a failure means "none known".
 */
export function useParkedGateways(): ReadonlySet<string> {
  const [parked, setParked] = useState<ReadonlySet<string>>(() => new Set());

  useEffect(() => {
    let cancelled = false;
    Promise.resolve()
      .then(() => apiClient.listRecentEvents({ limit: RECENT_WINDOW }))
      .then((events) => {
        if (!cancelled) setParked(parkedGatewayIds(events));
      })
      .catch(() => {
        // Best effort: without events no note is shown.
      });
    return () => {
      cancelled = true;
    };
  }, []);

  return parked;
}
