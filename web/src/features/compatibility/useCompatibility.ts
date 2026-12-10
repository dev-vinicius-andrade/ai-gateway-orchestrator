import { useCallback, useEffect, useRef, useState } from "react";

import { ApiError, apiClient } from "../../api/client";
import type {
  GatewayCompatibilityResult,
  GatewayConfiguration,
} from "../../api/types";
import { content as appContent } from "../../content";
import { useAsync } from "../../hooks/useAsync";
import { orderByPriority } from "../dashboard/useDashboard";

/** The subset of the API client the page needs; injectable for tests. */
export interface CompatibilityClient {
  listGatewayConfigurations(): Promise<GatewayConfiguration[]>;
  runGatewayCompatibility(id: string): Promise<GatewayCompatibilityResult>;
  createClaudeCodeCopy(id: string): Promise<GatewayConfiguration>;
}

export type CopyState =
  | { status: "idle" }
  | { status: "pending" }
  | { status: "created"; gateway: GatewayConfiguration }
  | { status: "error"; message: string };

export interface GatewayCheckState {
  running: boolean;
  /** Last successful result; kept while a new run is in flight. */
  result: GatewayCompatibilityResult | null;
  /** Inline message when the last run's request failed. */
  error: string | null;
  copy: CopyState;
}

export const IDLE_CHECK_STATE: GatewayCheckState = {
  running: false,
  result: null,
  error: null,
  copy: { status: "idle" },
};

/** ApiError carries a server-written message; anything else never reached the API. */
export function inlineErrorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  return appContent.errorNetworkMessage;
}

export function useCompatibility(client: CompatibilityClient = apiClient) {
  const { state, reload } = useAsync(() => client.listGatewayConfigurations());
  const [gateways, setGateways] = useState<GatewayConfiguration[] | null>(null);
  const [checks, setChecks] = useState<Record<string, GatewayCheckState>>({});
  const [runningAll, setRunningAll] = useState(false);
  const inFlightRef = useRef(new Map<string, Promise<void>>());
  const runningAllRef = useRef(false);

  useEffect(() => {
    if (state.status === "ready") setGateways(orderByPriority(state.data));
  }, [state]);

  const patch = useCallback(
    (id: string, change: Partial<GatewayCheckState>) =>
      setChecks((current) => ({
        ...current,
        [id]: { ...(current[id] ?? IDLE_CHECK_STATE), ...change },
      })),
    [],
  );

  const execute = useCallback(
    async (id: string) => {
      patch(id, { running: true, error: null });
      try {
        const result = await client.runGatewayCompatibility(id);
        patch(id, { running: false, result });
      } catch (error) {
        patch(id, { running: false, error: inlineErrorMessage(error) });
      }
    },
    [client, patch],
  );

  /** Runs one gateway's checks; a second call while it runs joins the first. */
  const run = useCallback(
    (id: string): Promise<void> => {
      const inFlight = inFlightRef.current.get(id);
      if (inFlight) return inFlight;

      const promise = execute(id).finally(() => inFlightRef.current.delete(id));
      inFlightRef.current.set(id, promise);
      return promise;
    },
    [execute],
  );

  /** Runs every gateway one after another, in priority order. */
  const runAll = useCallback(async () => {
    if (gateways === null || runningAllRef.current) return;

    runningAllRef.current = true;
    setRunningAll(true);
    try {
      for (const gateway of gateways) {
        await run(gateway.id);
      }
    } finally {
      runningAllRef.current = false;
      setRunningAll(false);
    }
  }, [gateways, run]);

  const createCopy = useCallback(
    async (id: string) => {
      patch(id, { copy: { status: "pending" } });
      try {
        const gateway = await client.createClaudeCodeCopy(id);
        patch(id, { copy: { status: "created", gateway } });
        reload();
      } catch (error) {
        patch(id, { copy: { status: "error", message: inlineErrorMessage(error) } });
      }
    },
    [client, patch, reload],
  );

  const anyRunning =
    runningAll || Object.values(checks).some((check) => check.running);

  return {
    gateways,
    isLoading: gateways === null && state.status !== "error",
    loadError: gateways === null && state.status === "error" ? state.error : null,
    reload,
    checkStateOf: (id: string): GatewayCheckState => checks[id] ?? IDLE_CHECK_STATE,
    anyRunning,
    run,
    runAll,
    createCopy,
  };
}
