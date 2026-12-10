/**
 * Dashboard UI copy, separated from components.
 */
export const dashboardContent = {
  heading: "Dashboard",
  refetchLabel: "Refresh",
  tiles: {
    totalGateways: "Gateways",
    totalGatewaysHint: (active: number) => `${active} active, tried in priority order, 1 first.`,
    highestPriority: "Highest priority",
    highestPriorityHint: "This gateway receives prompts first.",
    noActiveGateway: "No active gateway",
    ultraEnabled: "Ultra enabled",
    ultraEnabledHint: "Gateways currently set to ultra mode.",
  },
  status: {
    reachable: "Reachable",
    unreachable: "Unreachable",
    unknown: "Unknown",
    disabled: "Disabled",
    down: "Down",
  },
  statusChecking: "Checking…",
  labels: {
    priority: "Priority",
    model: "Model",
    effort: "Effort",
    provider: "Provider",
  },
  health: {
    /** Down periods before the breaker switches a gateway off (server default). */
    maxTrips: 3,
    downBadge: "Down",
    trialBadge: "Trial",
    downUntil: (time: string, trip: number, maxTrips: number) => `Down until ${time} (trip ${trip}/${maxTrips})`,
    trial: "Back from a down period; the next failure marks it down again.",
    failureStreak: (count: number) => (count === 1 ? "1 failure in a row" : `${count} failures in a row`),
    lastFailure: "Last failure",
    bringBack: "Bring back now",
    bringingBack: "Bringing back…",
    /** Visible label first, so speech input matches what is on screen. */
    bringBackAccessibleName: (label: string, name: string) => `${label}: ${name}`,
  },
  activity: {
    heading: "Recent activity",
    empty: "No relay activity yet.",
    unavailable: "Recent activity is unavailable right now.",
    openSessionAccessibleName: (session: string) => `Open session ${session}`,
  },
  empty: {
    title: "No gateways yet",
    description:
      "Add your first gateway to start routing prompts. Gateways are tried in priority order, from 1 (highest) down.",
    actionLabel: "Add a gateway",
  },
} as const;
