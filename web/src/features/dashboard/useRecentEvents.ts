import { useCallback, useState } from "react";

import { apiClient } from "../../api/client";
import type { RelayEvent } from "../../api/types";
import { usePolling } from "../../hooks/usePolling";

export const RECENT_EVENTS_POLL_MS = 5000;
export const RECENT_EVENTS_SHOWN = 10;

export type RecentEventsState =
  | { status: "loading" }
  | { status: "unavailable" }
  | { status: "ready"; events: RelayEvent[]; fetchedAt: number };

function newestFirst(events: readonly RelayEvent[]): RelayEvent[] {
  return [...events].sort((a, b) => b.occurredAt.localeCompare(a.occurredAt)).slice(0, RECENT_EVENTS_SHOWN);
}

/**
 * The last 10 relay events across sessions, newest first, refreshed every 5 s
 * while the page is visible. A failed first load is "unavailable"; a failed
 * refresh keeps the previous list.
 */
export function useRecentEvents(): RecentEventsState {
  const [state, setState] = useState<RecentEventsState>({ status: "loading" });

  const load = useCallback(async () => {
    try {
      // Deferred so a synchronous client failure becomes a rejection.
      const events = await Promise.resolve().then(() =>
        apiClient.listRecentEvents({ limit: RECENT_EVENTS_SHOWN }),
      );
      setState({ status: "ready", events: newestFirst(events), fetchedAt: Date.now() });
    } catch {
      setState((previous) => (previous.status === "ready" ? previous : { status: "unavailable" }));
    }
  }, []);

  usePolling(load, RECENT_EVENTS_POLL_MS);

  return state;
}
