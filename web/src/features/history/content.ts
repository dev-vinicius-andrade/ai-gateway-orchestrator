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
  tokens: {
    input: (count: string) => `Input ${count}`,
    cacheRead: (count: string) => `Cache read ${count}`,
    cacheWrite: (count: string) => `Cache write ${count}`,
    output: (count: string) => `Output ${count}`,
  },
  usage: {
    heading: "Usage by gateway",
    caption: "Days are counted in UTC.",
    periodLabel: "Period",
    periods: { 1: "Today", 7: "7 days", 30: "30 days" },
    columns: {
      gateway: "Gateway",
      requests: "Requests",
      inputTokens: "Input",
      cacheReadTokens: "Cache read",
      cacheWriteTokens: "Cache write",
      outputTokens: "Output",
    },
    total: "Total",
    empty: "No usage recorded in this period.",
  },
  empty: {
    title: "No prompts routed yet",
    description:
      "Each prompt the gateway routes appears here, newest first, with every gateway it tried.",
    actionLabel: "Refresh",
  },
} as const;
