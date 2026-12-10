import { useCallback, useState } from "react";

import { apiClient } from "../../api/client";
import type { SessionSummary } from "../../api/types";
import { usePolling } from "../../hooks/usePolling";

export const SESSIONS_POLL_MS = 5000;

export type SessionsState =
  | { status: "loading" }
  | { status: "error"; error: Error }
  | {
      status: "ready";
      sessions: SessionSummary[];
      /** Date.now() of the last successful fetch; relative times count from it. */
      fetchedAt: number;
      /** True when the latest refresh failed and the list is the previous one. */
      stale: boolean;
    };

function asError(error: unknown): Error {
  return error instanceof Error ? error : new Error(String(error));
}

/** The session list, refreshed every 5 s while the page is visible. */
export function useSessions() {
  const [state, setState] = useState<SessionsState>({ status: "loading" });

  const load = useCallback(async () => {
    try {
      const sessions = await apiClient.listSessions();
      setState({ status: "ready", sessions, fetchedAt: Date.now(), stale: false });
    } catch (error) {
      setState((previous) =>
        previous.status === "ready" ? { ...previous, stale: true } : { status: "error", error: asError(error) },
      );
    }
  }, []);

  usePolling(load, SESSIONS_POLL_MS);

  const retry = useCallback(() => {
    setState({ status: "loading" });
    void load();
  }, [load]);

  return { state, retry };
}
