/**
 * Routing history UI copy, separated from components.
 */
export const historyContent = {
  heading: "History",
  refetchLabel: "Refresh",
  outcome: {
    succeeded: "Succeeded",
    failover: "Failover",
    failed: "Failed",
  },
  servedBy: (gatewayName: string) => `served by ${gatewayName}`,
  modelSeparator: " · ",
  allFailed: "all gateways failed",
  attemptCount: (count: number) => (count === 1 ? "1 attempt" : `${count} attempts`),
  duration: (ms: number) => `${ms} ms`,
  attemptsLabel: "Attempts in the order tried",
  attemptOk: "ok",
  attemptFailed: "failed",
  empty: {
    title: "No prompts routed yet",
    description:
      "Each prompt the gateway routes appears here, newest first, with every gateway it tried.",
    actionLabel: "Refresh",
  },
} as const;
