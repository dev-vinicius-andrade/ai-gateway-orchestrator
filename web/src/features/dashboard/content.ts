/**
 * Dashboard UI copy, separated from components.
 */
export const dashboardContent = {
  heading: "Dashboard",
  refetchLabel: "Refresh",
  tiles: {
    totalGateways: "Gateways",
    highestPriority: "Highest priority",
    ultraEnabled: "Ultra enabled",
  },
  status: {
    configured: "Configured",
    unknown: "Unknown",
    unreachable: "Unreachable",
  },
  labels: {
    priority: "Priority",
    model: "Model",
    effort: "Effort",
    provider: "Provider",
  },
  empty: {
    title: "No gateways yet",
    description:
      "Add your first gateway to start routing prompts. Gateways are tried in priority order, from 1 (highest) down.",
    actionLabel: "Add a gateway",
  },
} as const;
