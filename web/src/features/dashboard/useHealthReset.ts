import { useCallback, useState } from "react";

import { apiClient } from "../../api/client";

export type HealthResetState =
  | { status: "idle" }
  | { status: "pending" }
  | { status: "error"; message: string };

/**
 * "Bring back now": clears the gateway's health record, then calls
 * `onDone` (the dashboard refresh). The server's ProblemDetails message is
 * kept on failure.
 */
export function useHealthReset(gatewayId: string, onDone: () => void) {
  const [state, setState] = useState<HealthResetState>({ status: "idle" });

  const bringBack = useCallback(async () => {
    setState({ status: "pending" });
    try {
      await apiClient.resetGatewayHealth(gatewayId);
      setState({ status: "idle" });
      onDone();
    } catch (error) {
      setState({ status: "error", message: error instanceof Error ? error.message : String(error) });
    }
  }, [gatewayId, onDone]);

  return { state, bringBack };
}
